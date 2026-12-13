using System.Collections.Concurrent;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Inventory;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using LunaShoppingList.Core;

namespace LunaShoppingList.Adapters;

/// <summary>
/// Counts what the logged-in character owns. Everything native is read on the framework thread inside
/// <see cref="IFramework.Update"/> and copied into managed dictionaries straight away; nothing native is kept across frames.
/// Bags and crystals are read live. The saddlebag, each retainer and each own house (while its Furnishings window is open) can only be read then, so what they held is
/// remembered per character in <c>owned-&lt;content id&gt;.json</c> in the plugin's config directory. AllaganTools, when
/// installed and tracking the same character, is asked for its retainer counts too. Results reach the draw thread as one
/// immutable snapshot swapped atomically; the draw thread never takes a lock and never reads native memory through this class.
/// </summary>
internal sealed unsafe class OwnedItemsService : IDisposable
{
    private static readonly GameInventoryType[] BagTypes =
    [
        GameInventoryType.Inventory1, GameInventoryType.Inventory2, GameInventoryType.Inventory3, GameInventoryType.Inventory4,
        GameInventoryType.Crystals,
    ];

    private static readonly GameInventoryType[] SaddlebagTypes = [GameInventoryType.SaddleBag1, GameInventoryType.SaddleBag2];
    private static readonly GameInventoryType[] PremiumSaddlebagTypes = [GameInventoryType.PremiumSaddleBag1, GameInventoryType.PremiumSaddleBag2];

    // The saddlebag window; its containers are only trusted while it is on screen.
    private static readonly string[] SaddlebagAddons = ["InventoryBuddy", "InventoryBuddy2"];

    // Equipped retainer gear is deliberately not counted.
    private static readonly (RetainerPlace Place, GameInventoryType Type)[] RetainerContainers =
    [
        (RetainerPlace.Bag1, GameInventoryType.RetainerPage1), (RetainerPlace.Bag2, GameInventoryType.RetainerPage2),
        (RetainerPlace.Bag3, GameInventoryType.RetainerPage3), (RetainerPlace.Bag4, GameInventoryType.RetainerPage4),
        (RetainerPlace.Bag5, GameInventoryType.RetainerPage5), (RetainerPlace.Bag6, GameInventoryType.RetainerPage6),
        (RetainerPlace.Bag7, GameInventoryType.RetainerPage7), (RetainerPlace.Crystals, GameInventoryType.RetainerCrystals),
        (RetainerPlace.Market, GameInventoryType.RetainerMarket),
    ];

    private static readonly GameInventoryType[] RetainerTypes = RetainerContainers.Select(c => c.Type).ToArray();

    // The interior furnishing containers: furniture placed in the house, and the storeroom. The appearance containers (fixtures)
    // and the exterior (yard) containers are deliberately not read.
    private static readonly GameInventoryType[] HousePlacedTypes =
    [
        GameInventoryType.HousingInteriorPlacedItems1, GameInventoryType.HousingInteriorPlacedItems2, GameInventoryType.HousingInteriorPlacedItems3,
        GameInventoryType.HousingInteriorPlacedItems4, GameInventoryType.HousingInteriorPlacedItems5, GameInventoryType.HousingInteriorPlacedItems6,
        GameInventoryType.HousingInteriorPlacedItems7, GameInventoryType.HousingInteriorPlacedItems8, GameInventoryType.HousingInteriorPlacedItems9,
        GameInventoryType.HousingInteriorPlacedItems10, GameInventoryType.HousingInteriorPlacedItems11, GameInventoryType.HousingInteriorPlacedItems12,
    ];

    private static readonly GameInventoryType[] HouseStoreroomTypes =
    [
        GameInventoryType.HousingInteriorStoreroom1, GameInventoryType.HousingInteriorStoreroom2, GameInventoryType.HousingInteriorStoreroom3,
        GameInventoryType.HousingInteriorStoreroom4, GameInventoryType.HousingInteriorStoreroom5, GameInventoryType.HousingInteriorStoreroom6,
        GameInventoryType.HousingInteriorStoreroom7, GameInventoryType.HousingInteriorStoreroom8, GameInventoryType.HousingInteriorStoreroom9,
        GameInventoryType.HousingInteriorStoreroom10, GameInventoryType.HousingInteriorStoreroom11,
    ];

    private static readonly GameInventoryType[] HouseTypes = [.. HousePlacedTypes, .. HouseStoreroomTypes];

    // The in-game Furnishings window. The house containers only hold current data while it is open, and this plugin never asks the
    // game to fill them (no housing request is ever sent): it only reads what the window already loaded.
    private const string FurnishingsAddon = "HousingGoods";

    // The estates whose ids count as the character's own (shared estates have two slots).
    private static readonly (EstateType Type, int Index)[] OwnedEstates =
    [
        (EstateType.PersonalEstate, 0), (EstateType.FreeCompanyEstate, 0), (EstateType.PersonalChambers, 0),
        (EstateType.ApartmentRoom, 0), (EstateType.SharedEstate, 0), (EstateType.SharedEstate, 1),
    ];

    // AllaganTools inventory categories: retainer bags (4), retainer market (9) and crystals (13). Crystals also cover the
    // character's own, which are left out by skipping the character's own id in the per-owner answer.
    private static readonly uint[] AllaganRetainerCategories = [4, 9, 13];

    private const long LiveIntervalMs = 1_000;
    private const long ExternalIntervalMs = 10_000;
    // Each looked-up item scans every tracked slot, so keep the per-frame batch small; a round of a few hundred items still finishes in a few seconds.
    private const int ExternalBatch = 5;
    private const long SaveDelayMs = 5_000;
    private const long SaveRetryMs = 60_000;
    private const long WantedTtlMs = 15_000;
    private const long ErrorLogIntervalMs = 60_000;
    private static readonly TimeSpan StampRefresh = TimeSpan.FromMinutes(1);

    private static readonly IReadOnlyDictionary<uint, int> NoCounts = new Dictionary<uint, int>();

    private readonly IDalamudPluginInterface pi;
    private readonly IFramework framework;
    private readonly IGameInventory inventory;
    private readonly IGameGui gameGui;
    private readonly IPlayerState player;
    private readonly ICondition condition;
    private readonly IPluginLog log;
    private readonly ICallGateSubscriber<bool> allaganInitialized;
    private readonly ICallGateSubscriber<ulong> allaganCurrentCharacter;
    private readonly ICallGateSubscriber<uint, bool, uint[], bool, Dictionary<ulong, uint>> allaganCountsByOwner;

    // Items the windows asked about recently (item id -> Environment.TickCount64 of the last ask); written by the draw thread.
    private readonly ConcurrentDictionary<uint, long> wanted = new();
    // Items asked about for the first time (or again after expiring), so they are queried without waiting for the next round.
    private readonly ConcurrentQueue<uint> newlyWanted = new();

    // Published state: replaced as a whole, never mutated after it is published.
    private Snapshot snapshot = new(0, null, new OwnedCache(), null);

    // Framework-thread state, guarded by tickGate so Dispose can never run alongside a tick.
    private readonly object tickGate = new();
    private bool disposed;
    private ulong contentId;
    private OwnedCache working = new();
    private bool workingChanged;
    // Bags and crystals of the current character; null until they have been read once.
    private IReadOnlyDictionary<uint, int>? live;
    private bool publishNeeded;
    private long nextLiveMs;

    // AllaganTools answers, kept per item and queried a batch at a time.
    private readonly Dictionary<uint, int> externalCounts = new();
    private readonly Queue<uint> externalQueue = new();
    private readonly HashSet<uint> externalQueued = new();
    private IReadOnlyDictionary<uint, int>? external;
    private bool externalAvailable;
    private bool externalChanged;
    private long nextExternalRoundMs;
    private bool externalErrorLogged;
    // The log side of a query round: a round runs from the first queued item to the empty queue, and only rounds the gate
    // lets through are written, because identical rounds repeat every few seconds while a window is open.
    private readonly RoundLogGate externalLogGate = new();
    private bool externalRunActive;
    private bool externalRunLogged;
    private bool externalFresh;
    private int externalRunDone;
    private long externalRunStartMs;

    private bool dirty;
    // Only capture times moved forward; written with the next real save or on unload, not on its own.
    private bool stampPending;
    private long saveDueMs;
    private bool saveBlocked;
    private bool saveErrorLogged;
    private long? lastTickErrorMs; // null until the first error: subtracting from long.MinValue overflows

    // Records of characters switched away from whose save failed, retried until written (content id -> record).
    private readonly Dictionary<ulong, OwnedCache> pendingSaves = new();
    private long pendingRetryMs;

    // The retainer currently open, if any (0 = none).
    private RetainerVisitGate gate = new();
    private ulong visitId;
    private bool visitCaptured;
    private DateTimeOffset visitLastVerifiedUtc;
    // Whether the first read of this visit, house visit or saddlebag opening is already in the log.
    private bool visitReadLogged;
    private bool houseReadLogged;
    private bool saddlebagReadLogged;

    // The house the character is inside, if any (0 = none), with the same visit bookkeeping as a retainer.
    private HouseVisitGate houseGate = new();
    private ulong houseVisitId;
    private bool houseVisitCaptured;
    private DateTimeOffset houseVisitLastVerifiedUtc;

    public OwnedItemsService(IDalamudPluginInterface pi, IFramework framework, IGameInventory inventory, IGameGui gameGui, IPlayerState player, ICondition condition, IPluginLog log)
    {
        this.pi = pi;
        this.framework = framework;
        this.inventory = inventory;
        this.gameGui = gameGui;
        this.player = player;
        this.condition = condition;
        this.log = log;
        allaganInitialized = pi.GetIpcSubscriber<bool>("AllaganTools.IsInitialized");
        allaganCurrentCharacter = pi.GetIpcSubscriber<ulong>("AllaganTools.CurrentCharacter");
        allaganCountsByOwner = pi.GetIpcSubscriber<uint, bool, uint[], bool, Dictionary<ulong, uint>>("AllaganTools.GetItemCountsByCharacter");
        framework.Update += OnUpdate;
    }

    /// <summary>The published record and whose it is (content id 0 = nobody). The record is never changed after publishing.</summary>
    internal (ulong ContentId, OwnedCache Cache) Current
    {
        get
        {
            var s = Volatile.Read(ref snapshot);
            return (s.ContentId, s.Cache);
        }
    }

    /// <summary>Whether any retainer of the current character was ever captured.</summary>
    public bool HasAnyRetainerData => Volatile.Read(ref snapshot).Cache.RetainerCount > 0;

    /// <summary>Whether AllaganTools is answering for the current character.</summary>
    public bool ExternalAvailable => Volatile.Read(ref snapshot).External is not null;

    /// <summary>The oldest retainer capture of the current character; <c>null</c> when none.</summary>
    public DateTimeOffset? OldestRetainerCapture => Volatile.Read(ref snapshot).Cache.OldestRetainerCapture;

    /// <summary>
    /// <see cref="Summarize"/> plus where each retainer holds <paramref name="itemId"/>, both from ONE read of the published snapshot so
    /// the two always agree. Allocates, so call it only while a tooltip is open, never per row per frame.
    /// </summary>
    public (OwnedSummary Summary, IReadOnlyList<RetainerLocation> Locations) SummarizeWithLocations(uint itemId)
    {
        var s = Volatile.Read(ref snapshot);
        return (SummarizeFrom(s, itemId), OwnedLookup.Locations(itemId, s.Cache));
    }

    /// <summary>Whether any house of the current character was ever captured.</summary>
    public bool HasAnyHouseData => Volatile.Read(ref snapshot).Cache.HouseCount > 0;

    /// <summary>
    /// <see cref="Summarize"/> plus where each remembered house holds <paramref name="itemId"/>, both from ONE read of the published
    /// snapshot. Allocates, so call it only while a tooltip is open, never per row per frame.
    /// </summary>
    public (OwnedSummary Summary, IReadOnlyList<HouseLocation> Houses) SummarizeWithHouses(uint itemId)
    {
        var s = Volatile.Read(ref snapshot);
        return (SummarizeFrom(s, itemId), OwnedLookup.HouseLocations(itemId, s.Cache));
    }

    /// <summary>
    /// What the current character owns of <paramref name="itemId"/>. Cheap (dictionary lookups on the published snapshot);
    /// safe to call from the draw thread every frame. Asking also marks the item for the next AllaganTools query.
    /// </summary>
    public OwnedSummary Summarize(uint itemId) => SummarizeFrom(Volatile.Read(ref snapshot), itemId);

    /// <summary>
    /// <see cref="Summarize"/> and the record it was made from, both from ONE read of the published snapshot, for live progress.
    /// Allocates a little; the results window calls it four times a second per item, never per frame.
    /// </summary>
    public OwnedReading Reading(uint itemId)
    {
        var s = Volatile.Read(ref snapshot);
        return OwnedReading.From(s.ContentId, SummarizeFrom(s, itemId), s.Cache);
    }

    private OwnedSummary SummarizeFrom(Snapshot s, uint itemId)
    {
        var now = Environment.TickCount64;
        if (wanted.TryAdd(itemId, now))
            newlyWanted.Enqueue(itemId);
        else
            wanted[itemId] = now;
        var ext = s.External;
        return OwnedLookup.Summarize(itemId, s.Live, s.Cache, ext is null ? null : id => ext.TryGetValue(id, out var n) ? n : null);
    }

    public void Dispose()
    {
        framework.Update -= OnUpdate;
        lock (tickGate)
        {
            if (disposed) return;
            disposed = true;
            try
            {
                EndVisit();
                EndHouseVisit();
                if (dirty || stampPending)
                    Save(Environment.TickCount64);
                RetryPendingSaves(Environment.TickCount64);
            }
            catch (Exception ex)
            {
                log.Warning(ex, "Saving the owned-items record on unload failed");
            }
        }
    }

    private void OnUpdate(IFramework _)
    {
        lock (tickGate)
        {
            if (disposed) return;
            var ms = Environment.TickCount64;
            try
            {
                Tick(ms, DateTimeOffset.UtcNow);
            }
            catch (Exception ex)
            {
                // Never once per frame: a fault that repeats every tick is logged at most once a minute.
                if (lastTickErrorMs is not long loggedAt || ms - loggedAt >= ErrorLogIntervalMs)
                {
                    lastTickErrorMs = ms;
                    log.Warning(ex, "Counting owned items failed");
                }
            }
            finally
            {
                if (publishNeeded)
                    Publish();
            }
        }
    }

    private void Tick(long ms, DateTimeOffset now)
    {
        var current = player.IsLoaded ? player.ContentId : 0UL;
        if (current != contentId)
            SwitchCharacter(current, ms);

        if (pendingSaves.Count > 0 && ms >= pendingRetryMs)
            RetryPendingSaves(ms);

        if (contentId == 0)
            return;

        TickRetainer(ms, now);
        TickHouse(ms, now);

        if (ms >= nextLiveMs)
        {
            nextLiveMs = ms + LiveIntervalMs;
            ReadLive();
            CaptureSaddlebag(now);
        }

        TickExternal(ms);

        if (dirty && ms >= saveDueMs)
            Save(ms);
    }

    // ---- Character ----

    private void SwitchCharacter(ulong newId, long ms)
    {
        var startedMs = Environment.TickCount64;
        log.Debug("Switching the owned-items record (character logged in: {LoggedIn})", newId != 0);
        // Finish the old character completely before anything of the new one is read: the two are never mixed.
        EndVisit();
        EndHouseVisit();
        if (contentId != 0 && (dirty || stampPending) && !saveBlocked && !TryWrite(contentId, working))
        {
            // Kept, not dropped: retried on the normal schedule and on unload, against that character's own file.
            pendingSaves[contentId] = working;
            pendingRetryMs = ms + SaveRetryMs;
        }

        // The new record is in place before the new id is, so the old record is never attached to the new character.
        // Switching back to a character whose save is still pending resumes that unsaved record instead of the older file.
        OwnedCache? held = null;
        var resumed = newId != 0 && pendingSaves.Remove(newId, out held);
        var blocked = false;
        working = resumed && held is not null ? held : newId == 0 ? new OwnedCache() : Load(newId, out blocked);
        workingChanged = true;
        contentId = newId;
        saveBlocked = blocked;

        live = null;
        dirty = resumed;
        saveDueMs = ms + SaveDelayMs;
        stampPending = false;
        saveErrorLogged = false;
        gate = new RetainerVisitGate();
        ResetVisit(0);
        houseGate = new HouseVisitGate();
        ResetHouseVisit(0);
        nextLiveMs = 0;
        nextExternalRoundMs = 0;
        DropExternal();
        publishNeeded = true;
        saddlebagReadLogged = false;
        log.Debug("Owned-items record ready: {Retainers} retainers, {Houses} houses in {Ms} ms", working.RetainerCount, working.HouseCount, Environment.TickCount64 - startedMs);
    }

    private string CachePath(ulong id) => Path.Combine(pi.GetPluginConfigDirectory(), $"owned-{id}.json");

    private OwnedCache Load(ulong id, out bool blocked)
    {
        blocked = false;
        var path = CachePath(id);
        try
        {
            if (!File.Exists(path))
                return new OwnedCache();
            if (OwnedCache.TryFromJson(File.ReadAllText(path), out var cache))
                return cache;
        }
        catch (Exception ex)
        {
            // A file that exists but cannot be read is never overwritten by what little this session sees.
            blocked = true;
            log.Warning(ex, "Reading the owned-items record failed; retainer and saddlebag counts will not be saved this session");
            return new OwnedCache();
        }

        // Corrupt or from an unknown version: set it aside so nothing in it is lost, then start a fresh record.
        try
        {
            var bad = UnusedBadPath(path);
            File.Move(path, bad);
            log.Warning($"The owned-items record could not be read and was kept as {Path.GetFileName(bad)}; starting a new one");
        }
        catch (Exception ex)
        {
            blocked = true;
            log.Warning(ex, "The owned-items record could not be read or set aside; retainer and saddlebag counts will not be saved this session");
        }
        return new OwnedCache();
    }

    // An earlier backup is never overwritten: the plain name if it is free, otherwise a timestamped one.
    private static string UnusedBadPath(string path)
    {
        var plain = path + ".bad";
        if (!File.Exists(plain))
            return plain;
        var stamped = $"{path}.{DateTime.UtcNow:yyyyMMddHHmmss}";
        var candidate = stamped + ".bad";
        for (var n = 2; File.Exists(candidate); n++)
            candidate = $"{stamped}-{n}.bad";
        return candidate;
    }

    private void Save(long ms)
    {
        if (saveBlocked || contentId == 0)
        {
            dirty = false;
            stampPending = false;
            return;
        }
        if (TryWrite(contentId, working))
        {
            dirty = false;
            stampPending = false;
        }
        else
        {
            // Any failure waits a minute before the next try, so a persistent fault is not retried every frame.
            dirty = true;
            saveDueMs = ms + SaveRetryMs;
        }
    }

    private void RetryPendingSaves(long ms)
    {
        foreach (var (id, cache) in pendingSaves.ToList())
        {
            if (TryWrite(id, cache))
                pendingSaves.Remove(id);
        }
        pendingRetryMs = ms + SaveRetryMs;
    }

    private bool TryWrite(ulong id, OwnedCache cache)
    {
        var path = CachePath(id);
        var temp = path + ".tmp";
        var startedMs = Environment.TickCount64;
        log.Debug("Saving the owned-items record");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp, cache.ToJson());
            File.Move(temp, path, overwrite: true);
            log.Debug("Saved the owned-items record in {Ms} ms", Environment.TickCount64 - startedMs);
            return true;
        }
        catch (Exception ex)
        {
            if (!saveErrorLogged)
            {
                saveErrorLogged = true;
                log.Warning(ex, "Saving the owned-items record failed; will retry");
            }
            return false;
        }
    }

    /// <summary>Publishes the changed cache; <paramref name="contentsChanged"/> also schedules a save a few seconds later.</summary>
    private void MarkChanged(long ms, bool contentsChanged = true)
    {
        workingChanged = true;
        publishNeeded = true;
        if (!contentsChanged)
        {
            stampPending = true;
            return;
        }
        if (!dirty)
        {
            dirty = true;
            saveDueMs = ms + SaveDelayMs;
        }
    }

    // ---- Live bags and crystals ----

    private void ReadLive()
    {
        if (!AllLoaded(BagTypes))
            return;
        var first = live is null;
        if (first)
            log.Debug("Reading the bags and crystals");
        var counts = Count(BagTypes);
        if (first)
            log.Debug("Read the bags and crystals: {Kinds} item kinds", counts.Count);
        if (live is not null && OwnedCounting.SameCounts(counts, live))
            return;
        live = counts;
        publishNeeded = true;
    }

    // ---- Saddlebag ----

    private void CaptureSaddlebag(DateTimeOffset now)
    {
        // Read only while the saddlebag window is on screen and its containers are loaded; otherwise the record stays as it was.
        var open = SaddlebagOpen();
        if (!open)
            saddlebagReadLogged = false;
        if (!open || !AllLoaded(SaddlebagTypes))
            return;
        if (!saddlebagReadLogged)
        {
            saddlebagReadLogged = true;
            log.Debug("Reading the saddlebag");
        }
        var counts = Count(SaddlebagTypes);
        foreach (var type in PremiumSaddlebagTypes)
        {
            if (IsLoaded(type))
                AddContainer(counts, type);
        }

        var existing = working.Saddlebag;
        var same = existing is not null && OwnedCounting.SameCounts(existing.Items, counts);
        if (same && now - existing!.CapturedUtc < StampRefresh)
            return;
        working.ReplaceSaddlebag(now, counts);
        MarkChanged(Environment.TickCount64, contentsChanged: !same);
        if (!same)
            log.Information("Filed the saddlebag: {Kinds} item kinds, {Total} items", counts.Count, counts.Values.Sum(v => (long)v));
    }

    private bool SaddlebagOpen()
    {
        foreach (var name in SaddlebagAddons)
        {
            if (gameGui.GetAddonByName(name).IsVisible)
                return true;
        }
        return false;
    }

    // ---- Retainers ----

    private void TickRetainer(long ms, DateTimeOffset now)
    {
        // The retainer whose window is open right now; 0 as soon as it is closed.
        var order = ItemOrderModule.Instance();
        var id = order == null ? 0UL : order->ActiveRetainerId;
        var manager = RetainerManager.Instance();

        if (id != visitId)
        {
            EndVisit();
            ResetVisit(id);
        }

        // Every container must be loaded; a retainer that is still loading keeps its previous record.
        var ready = id != 0 && manager != null && manager->IsReady
            && AllLoaded(RetainerTypes);
        // The gate waits after every change of retainer and wants the same contents twice before the first capture.
        if (!gate.ShouldRead(id, ready, ms))
            return;
        if (!visitReadLogged)
        {
            visitReadLogged = true;
            log.Debug("Reading retainer ..{Retainer}", SessionLog.ShortId(id));
        }

        // Each container is counted on its own so the record says where an item is, not just that it is there.
        var places = new Dictionary<RetainerPlace, IReadOnlyDictionary<uint, int>>();
        foreach (var (place, type) in RetainerContainers)
            places[place] = Count([type]);
        if (!gate.Offer(places, ms))
            return;

        var existing = FindRetainer(id);
        var name = RetainerName(manager, id) ?? existing?.Name ?? string.Empty;
        var same = existing is not null
            && existing.Name == name
            && OwnedCounting.SamePlaces(existing.Places, places);

        if (!visitCaptured || !same || now - existing!.CapturedUtc >= StampRefresh)
        {
            working.ReplaceRetainer(id, name, now, places);
            // The first capture of a visit is saved even when nothing changed, so the record says this visit happened.
            MarkChanged(ms, contentsChanged: !visitCaptured || !same);
            if (!visitCaptured || !same)
                log.Information("Filed retainer ..{Retainer}: {Kinds} item kinds, {Total} items", SessionLog.ShortId(id),
                    places.Values.SelectMany(p => p.Keys).Distinct().Count(), places.Values.SelectMany(p => p.Values).Sum(v => (long)v));
        }
        visitCaptured = true;
        visitLastVerifiedUtc = now;
    }

    private static string? RetainerName(RetainerManager* manager, ulong id)
    {
        if (manager == null)
            return null;
        foreach (ref var r in manager->Retainers)
        {
            if (r.RetainerId == id)
                return r.NameString;
        }
        return null;
    }

    /// <summary>When a retainer closes, its record is stamped with the last time its contents were confirmed. Reads no native memory.</summary>
    private void EndVisit()
    {
        if (visitId == 0 || !visitCaptured)
            return;
        var existing = FindRetainer(visitId);
        if (existing is not null && existing.CapturedUtc < visitLastVerifiedUtc)
        {
            OwnedCounting.CopyRetainer(working, existing, visitLastVerifiedUtc);
            MarkChanged(Environment.TickCount64);
        }
        visitCaptured = false;
    }

    private void ResetVisit(ulong id)
    {
        visitId = id;
        visitCaptured = false;
        visitLastVerifiedUtc = default;
        visitReadLogged = false;
    }

    private RetainerSnapshot? FindRetainer(ulong id)
    {
        foreach (var r in working.Retainers)
        {
            if (r.Id == id)
                return r;
        }
        return null;
    }

    // ---- Houses ----

    /// <summary>
    /// Reads the furnishings of the character's own house while its Furnishings window is open, and files them under that house.
    /// Read only: no housing request is ever sent. Every gate below must hold, otherwise the record stays as it was.
    /// </summary>
    private void TickHouse(long ms, DateTimeOffset now)
    {
        ulong id = 0;
        var ready = false;
        HouseId house = default;
        var manager = HousingManager.Instance();
        // Never while changing zones, and only once the housing territory itself is loaded.
        if (!condition[ConditionFlag.BetweenAreas] && !condition[ConditionFlag.BetweenAreas51]
            && manager != null && manager->CurrentTerritory != null && manager->CurrentTerritory->IsLoaded()
            && manager->IsInside() && !manager->IsInWorkshop())
        {
            house = manager->GetCurrentIndoorHouseId();
            if (house.Id != 0 && house.Id != ulong.MaxValue && !house.IsWorkshop)
            {
                id = house.Id;
                // A friend's house is never recorded; every container must be loaded, or none is read.
                ready = FurnishingsOpen() && IsOwnHouse(manager, id) && AllLoaded(HouseTypes);
            }
        }

        if (id != houseVisitId)
        {
            EndHouseVisit();
            ResetHouseVisit(id);
        }

        // The gate waits after every change of house and wants the same contents twice before the first capture.
        if (!houseGate.ShouldRead(id, ready, ms))
            return;
        if (!houseReadLogged)
        {
            houseReadLogged = true;
            log.Debug("Reading house ..{House}", SessionLog.ShortId(id));
        }

        var places = new Dictionary<HousePlace, IReadOnlyDictionary<uint, int>>
        {
            [HousePlace.Placed] = Count(HousePlacedTypes),
            [HousePlace.Storeroom] = Count(HouseStoreroomTypes),
        };
        if (!houseGate.Offer(places, ms))
            return;

        var existing = FindHouse(id);
        var label = HouseLabel(house);
        var same = existing is not null
            && existing.Label == label
            && OwnedCounting.SameHousePlaces(existing.Places, places);

        if (!houseVisitCaptured || !same || now - existing!.CapturedUtc >= StampRefresh)
        {
            working.ReplaceHouse(id, label, now, places);
            // The first capture of a visit is saved even when nothing changed, so the record says this visit happened.
            MarkChanged(ms, contentsChanged: !houseVisitCaptured || !same);
            if (!houseVisitCaptured || !same)
                log.Information("Filed house ..{House}: {Kinds} item kinds, {Total} items", SessionLog.ShortId(id),
                    places.Values.SelectMany(p => p.Keys).Distinct().Count(), places.Values.SelectMany(p => p.Values).Sum(v => (long)v));
        }
        houseVisitCaptured = true;
        houseVisitLastVerifiedUtc = now;
    }

    private bool FurnishingsOpen() => gameGui.GetAddonByName(FurnishingsAddon).IsVisible;

    /// <summary>The character may edit this house, or it is one of the character's own estates.</summary>
    private static bool IsOwnHouse(HousingManager* manager, ulong id)
    {
        if (manager->HasHousePermissions())
            return true;
        foreach (var (type, index) in OwnedEstates)
        {
            if (HousingManager.GetOwnedHouseId(type, index).Id == id)
                return true;
        }
        return false;
    }

    /// <summary>"Apartment room N", "Private chamber N" or "W{ward} P{plot}" (ward and plot shown from 1).</summary>
    private static string HouseLabel(HouseId house)
    {
        if (house.IsApartment)
            return $"Apartment room {house.RoomNumber}";
        if (house.RoomNumber > 0)
            return $"Private chamber {house.RoomNumber}";
        return $"W{house.WardIndex + 1} P{house.PlotIndex + 1}";
    }

    /// <summary>When the character leaves a house, its record is stamped with the last time its contents were confirmed. Reads no native memory.</summary>
    private void EndHouseVisit()
    {
        if (houseVisitId == 0 || !houseVisitCaptured)
            return;
        var existing = FindHouse(houseVisitId);
        if (existing is not null && existing.CapturedUtc < houseVisitLastVerifiedUtc)
        {
            working.ReplaceHouse(existing.Id, existing.Label, houseVisitLastVerifiedUtc, existing.Places);
            MarkChanged(Environment.TickCount64);
        }
        houseVisitCaptured = false;
    }

    private void ResetHouseVisit(ulong id)
    {
        houseVisitId = id;
        houseVisitCaptured = false;
        houseVisitLastVerifiedUtc = default;
        houseReadLogged = false;
    }

    private HouseSnapshot? FindHouse(ulong id)
    {
        foreach (var h in working.Houses)
        {
            if (h.Id == id)
                return h;
        }
        return null;
    }

    // ---- AllaganTools ----

    /// <summary>
    /// Asks AllaganTools about the items the windows show: every item once per round (every few seconds), and an item asked about
    /// for the first time straight away. At most a small batch (5) of items per frame, because each lookup scans every tracked slot, so no single frame does all the work.
    /// </summary>
    private void TickExternal(long ms)
    {
        if (ms >= nextExternalRoundMs)
        {
            nextExternalRoundMs = ms + ExternalIntervalMs;
            foreach (var (item, askedMs) in wanted)
            {
                if (ms - askedMs > WantedTtlMs)
                    wanted.TryRemove(item, out _);
            }
            foreach (var item in externalCounts.Keys.ToList())
            {
                if (!wanted.ContainsKey(item) && externalCounts.Remove(item))
                    externalChanged = true;
            }
            foreach (var item in wanted.Keys)
                QueueExternal(item);
        }
        while (newlyWanted.TryDequeue(out var fresh))
        {
            externalFresh = true;
            QueueExternal(fresh);
        }

        if (externalQueue.Count > 0)
        {
            try
            {
                StartExternalRun(ms);
                if (!ExternalReady())
                {
                    if (externalRunLogged)
                        log.Debug("Allagan Tools count query stopped: it is not ready or is tracking another character");
                    DropExternal();
                    return;
                }
                if (!externalAvailable)
                {
                    externalAvailable = true;
                    externalChanged = true;
                }
                for (var n = 0; n < ExternalBatch && externalQueue.TryDequeue(out var item); n++)
                {
                    externalQueued.Remove(item);
                    var count = RetainerCountFromAllagan(item);
                    externalRunDone++;
                    if (!externalCounts.TryGetValue(item, out var had) || had != count)
                    {
                        externalCounts[item] = count;
                        externalChanged = true;
                    }
                }
                externalErrorLogged = false;
                if (externalQueue.Count == 0)
                    EndExternalRun();
            }
            catch (IpcNotReadyError)
            {
                // Not installed or not loaded: a normal state, shown as no external source.
                if (externalRunLogged)
                    log.Debug("Allagan Tools count query stopped: it is not loaded");
                DropExternal();
                return;
            }
            catch (Exception ex)
            {
                if (externalRunLogged)
                    log.Debug("Allagan Tools count query failed after {Count} items", externalRunDone);
                DropExternal();
                if (!externalErrorLogged)
                {
                    externalErrorLogged = true;
                    log.Debug(ex, "AllaganTools did not answer; using this plugin's own retainer record");
                }
                return;
            }
        }

        if (externalChanged)
        {
            externalChanged = false;
            external = externalAvailable ? new Dictionary<uint, int>(externalCounts) : null;
            publishNeeded = true;
        }
    }

    // Called with a non-empty queue; does nothing while a round is already running or Allagan Tools is not there.
    private void StartExternalRun(long ms)
    {
        if (externalRunActive || !allaganInitialized.HasFunction || !allaganCurrentCharacter.HasFunction || !allaganCountsByOwner.HasFunction)
            return;
        externalRunActive = true;
        externalRunDone = 0;
        externalRunStartMs = ms;
        externalRunLogged = externalLogGate.Allow(externalQueue.Count, externalFresh, ms);
        externalFresh = false;
        if (externalRunLogged)
            log.Debug("Allagan Tools count query starting: {Count} items", externalQueue.Count);
    }

    private void EndExternalRun()
    {
        if (externalRunLogged)
            log.Debug("Allagan Tools count query done: {Count} items in {Ms} ms", externalRunDone, Environment.TickCount64 - externalRunStartMs);
        externalRunActive = false;
        externalRunLogged = false;
    }

    private void QueueExternal(uint item)
    {
        if (externalQueued.Add(item))
            externalQueue.Enqueue(item);
    }

    /// <summary>Whether AllaganTools is loaded, initialized and tracking this very character (it answers 0 for everything otherwise).</summary>
    private bool ExternalReady()
    {
        if (!allaganInitialized.HasFunction || !allaganCurrentCharacter.HasFunction || !allaganCountsByOwner.HasFunction)
            return false;
        return allaganInitialized.InvokeFunc() && allaganCurrentCharacter.InvokeFunc() == contentId;
    }

    /// <summary>The item's count over this character's retainers: every owner AllaganTools reports except the character itself.</summary>
    private int RetainerCountFromAllagan(uint item)
    {
        var byOwner = allaganCountsByOwner.InvokeFunc(item, true, AllaganRetainerCategories, false);
        long sum = 0;
        if (byOwner is not null)
        {
            foreach (var (owner, count) in byOwner)
            {
                if (owner != contentId)
                    sum += count;
            }
        }
        return (int)Math.Min(sum, int.MaxValue);
    }

    /// <summary>Forgets every AllaganTools answer and shows it as unavailable until it answers for this character again.</summary>
    private void DropExternal()
    {
        externalCounts.Clear();
        externalQueue.Clear();
        externalQueued.Clear();
        externalRunActive = false;
        externalRunLogged = false;
        externalChanged = false;
        externalAvailable = false;
        if (external is not null)
        {
            external = null;
            publishNeeded = true;
        }
    }

    // ---- Publishing ----

    private void Publish()
    {
        publishNeeded = false;
        var cache = workingChanged ? OwnedCounting.Copy(working) : Volatile.Read(ref snapshot).Cache;
        workingChanged = false;
        Volatile.Write(ref snapshot, new Snapshot(contentId, live, cache, external));
    }

    // ---- Native reads (framework thread only; counts are copied out immediately) ----

    private Dictionary<uint, int> Count(GameInventoryType[] types)
    {
        var counts = new Dictionary<uint, int>();
        foreach (var type in types)
            AddContainer(counts, type);
        return counts;
    }

    private void AddContainer(Dictionary<uint, int> counts, GameInventoryType type)
    {
        // High-quality and normal copies are summed under the base item id.
        foreach (var item in inventory.GetInventoryItems(type))
            OwnedCounting.Add(counts, item.BaseItemId, (int)item.Quantity);
    }

    private static bool AllLoaded(GameInventoryType[] types)
    {
        foreach (var type in types)
        {
            if (!IsLoaded(type))
                return false;
        }
        return true;
    }

    private static bool IsLoaded(GameInventoryType type)
    {
        // IGameInventory does not say whether a container holds current data, so ask the game directly.
        var manager = InventoryManager.Instance();
        if (manager == null)
            return false;
        var container = manager->GetInventoryContainer((InventoryType)(int)type);
        return container != null && container->IsLoaded;
    }

    /// <summary><paramref name="Live"/> is <c>null</c> until the bags of <paramref name="ContentId"/> have been read once.</summary>
    private sealed record Snapshot(ulong ContentId, IReadOnlyDictionary<uint, int>? Live, OwnedCache Cache, IReadOnlyDictionary<uint, int>? External);
}

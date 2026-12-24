# Luna Shopping List

**Turn a crafting list into a shopping list that tells you which world to buy each thing on.**

Luna Shopping List is a Dalamud plugin for Final Fantasy XIV. Open one of your
Artisan or Allagan Tools crafting lists, or a list you made in the plugin, and
press Find prices. It asks Universalis what everything costs right now and shows
each item once, with the worlds selling it. Pick where to buy each thing
yourself, or let it suggest the plan with the fewest worlds for what you're
willing to spend. It also counts what you already own and can leave that off the
bill, and it reads and writes Teamcraft, Artisan and Allagan Tools lists.

It never buys anything for you. If you have Lifestream, clicking a world name
asks Lifestream to take you there.

I use it for my own crafting and fix bugs as I hit them. If you find one, open
an issue here and say what you did.

## Add the repository in the game

One Dalamud repository carries all of LunaBelleElite's plugins, so you only add it
once.

1. Type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this address:
   `https://raw.githubusercontent.com/LunaBelleElite/LunaPlugins/main/repo.json`
3. Click the plus button, then **Save and Close**.
4. Open `/xlplugins`, search for **Luna Shopping List** and install it.

## Pick a list

Type `/lsl` to open the list browser. It has four tabs. A list you pick opens in its own window, and
Find prices there opens a results window. You can have several of each open at
once. Above the tabs sit **Untick crafted items when a
list opens** and **Ignore listings older than (hours)**, and both apply to every
list. Tick the first and lists open with every craftable ingredient unticked, so
you only buy raw materials. Each list and where to buy window keeps the size you give it, and a new one starts at the last size you set.

**Artisan crafting lists.** Click a list to open it. The filter box narrows the
names, and **Refresh lists** reads them from Artisan again. Artisan's premade and
relic lists can't be read here. Copy them with Artisan's **Export List** and use
the Import / Export tab.

**Allagan Tools lists.** Click one of your Allagan Tools craft lists to open it.
The materials are worked out with subcrafts, the same as in My shopping lists.
**Save as shopping list** keeps a copy you can edit. If Allagan Tools isn't
loaded, the tab says so.

**My shopping lists.** Lists you build yourself.

1. Name the list and press **Create** or Enter.
2. Select it, type an item name and pick it from the suggestions. The words can
   be in any order. Only items sold on the market board are offered.
3. Set the quantity. **Add** puts the item on the list as it is. **Add with
   subcrafts** keeps it as a goal and works out the raw materials for all your
   goals together, crystals included, so a part that two goals share is only
   counted once. Where several recipes make an item, it uses the first one.
   The button is greyed out for items that can't be crafted.
4. Change a quantity and the materials follow. **Remove** takes a row or goal
   off. You can't edit the materials, because they're worked out for you.
5. **Shop for this list** opens it. **Rename** and **Delete** are there too.
   Delete changes to **Confirm delete**, so you press it twice.

**Import / Export.**

- Import: paste a Teamcraft import link, an Artisan list from **Export List**,
  or lines like `3x Iron Ore` (Teamcraft's **Copy as Text** gives you those),
  and press **Parse**. **Paste from clipboard** fills the box for you. It says
  what it found and lists any lines it couldn't match.
- Then press **Save as shopping list** or **Open without saving**. Tick **Break
  down into raw materials** before saving if you want crafts swapped for their
  materials.
- Export: pick a list. **Open in Teamcraft** opens Teamcraft's import page in
  your browser. **Copy for Artisan** copies the list with every subcraft, ready
  for Artisan's **Import List From Clipboard (Artisan Export)**, and works for My
  shopping lists only. **Copy Teamcraft link** copies a link to send someone.
  They open it in a browser, not in Teamcraft's import dialog. **Send to
  Allagan Tools** makes a new craft list there. Allagan Tools can't delete
  lists over its API, so sending twice makes two, and high quality isn't kept.
  The plugin reads the list back and tells you if Allagan Tools didn't take it.
- Exports only include items that can be crafted, and tell you what was left out.

## Choose what to buy

The list window shows every ingredient with a **Buy** box.

- **Where to shop**: **My region (cross-world)** covers the worlds you can reach
  from a main-city aetheryte. **All data centers** adds the regions Data Center
  Travel reaches. From North America that's Europe and Materia (Oceania), from
  Europe it's North America and Materia, and from Japan it's Materia. The North
  America and Europe route is temporary, so the list follows whatever the game
  allows. Every list window shares this choice.
- Untick anything you don't want to buy. **Tick all** ticks every row, and reads
  **Untick all** once they're all ticked. Your ticks are saved for Artisan lists
  and My shopping lists.
- **Untick items I have enough of** unticks rows where your bags, saddlebag and
  retainers already cover the quantity. It doesn't count your house.
- **Untick items in my house** unticks rows your house already covers.
- **Untick crafted items** unticks everything that can be crafted, so only raw
  materials are left. Crystals, shards and clusters stay as they are. If recipe
  data is still loading, it asks you to press it again.
- Those three buttons also untick rows you ticked by hand, and leave a row
  ticked if its count isn't known yet. **Undo** takes back the last button you
  pressed. It only goes back one step, and loading the list or ticking a row
  yourself clears it.
- Hover a greyed-out button to see why. Find prices needs at least one row
  ticked.
- **Buy only what I lack**, next to Find prices, is off until you tick it. Once
  it's ticked, Find prices only looks up what's left after your bags, saddlebag
  and retainers. The results count what you already hold, and a dim note
  lists items you already have enough of.
- **Ignore listings older than (hours)**, above the list browser's tabs, skips
  old listings. It starts at 24, and 0 turns it off. The results say how many
  listings were hidden.
- Click a column header to sort, click again to reverse it, and once more to
  put the list's own order back.
- **Reload list** reads the list again. Use it after changing the list somewhere
  else, or when the window says recipe data is still loading. If recipe data
  fails to load, it tries 3 times and stops, and Reload list starts it again.
- **Find prices** asks Universalis for prices and opens the results window.
  **Cancel build** stops it.

The columns:

- **On you** counts your bags, crystals and saddlebag. **Retainers** counts what
  your retainers hold, market listings included, and hovering it shows which
  retainer. **House** counts furniture placed in your house and its storeroom,
  and hovering it shows each house. A green number means you have enough. A `-`
  means it doesn't know yet.
- **Vendor** shows when an NPC sells the item, for gil or a currency. Hover it
  for the vendor and where they stand.
- An item no vendor sells says **Craftable** if it can be crafted. A craftable
  item that does have a vendor gets (craftable) after the vendor.
- A known monster drop adds "monster drop", as in **Craftable, monster drop**.
  Hover it for a pointer to the Monster Loot Hunter plugin, which can tell you
  which monsters.

## Plan the route

- **Willing to pay extra** takes a percent or an amount of gil over the cheapest
  total, and picks the plan with the fewest worlds within that. Click another
  option in the list to use it, or **Reset to cheapest** to go back.
- The item list on the left follows the route, first world first. Items start
  collapsed, so open one to see every world selling it. Untick **Show item
  list** to give the route the whole window.
- The market board only sells whole stacks, so every plan buys whole stacks. A
  world's line reads like `buy 2 stacks (20 + 99), 119 units`. Buying more than
  you need is sometimes the cheapest plan, and the item then shows `surplus 19`.
  If the market doesn't have enough, it shows `short by N`.
- The small **-** and **+** buttons in the **Buy here** box step through the
  amounts you can really buy. A number you type rounds up to the next one. The
  totals follow, and the header says the plan was edited by hand.
- The **Route** panel lists each world and what to buy there. If you shop on
  more than one data center, the worlds sit under a heading for each, with its
  gil subtotal. Click an item name to copy it for the market board search.
- Click a world name, in the route or in an open item, to ask Lifestream to take
  you there. If it can't go, Lifestream tells you in the game.
- Under **Your choices**, a list you craft from shows what the finished items sell for
  and your profit. Pick the world you sell on, which starts as your home world,
  and whether to price HQ or NQ. You get the profit after taxes (the 5% you pay
  buying and the 5% market tax) and before the market tax, and it follows the plan as you change worlds. Each item is priced at
  the lowest listing on that world minus 1 gil, and every one is assumed to sell.
  If an item has no listing of that quality there, it names the item and shows no
  profit. Pasted and Teamcraft lists don't show it.
- The **Age** column marks a listing stale when it's over a day old.
- Press Find prices again to refresh. Quantities you typed are reset, and the
  budget stays.

## Sold already? Get a new route for it

Right-click the item's name in the route and pick **Not there**, and that item
won't be offered on that world again. If you were buying several stacks and only
some had gone, mark just those. If you can't get to a world at all, right-click
its name and pick **World unreachable**. Then press **Find new places for marked
items** at the top. A second window opens with a new route for only what you're
still short, and your first route stays where it is. You can mark things in the
new window too.

Marks are remembered for 15 minutes on that list, even if you press Find prices
again. A line starting **Skipping:** shows what is being left out, and **Clear**
forgets it all. Marks aren't saved, so reloading the plugin drops them too.

## It counts down while you buy

Leave the results window open as you go. An item you bought part of reads like
`have 180 of 300, 120 to go`, or `got` in place of `have` when Buy only what I
lack is off. Once you have enough it's marked done and stays done, and a world is
done when everything you were buying there has arrived. The worlds and stacks
don't move around under you. If it can't tell which world something came from,
it ticks them off in route order. Saddlebag and retainer counts only change when
you open them. Press Find prices again and the count starts over.

A very quick retainer withdrawal, such as Artisan's, can be counted as a
purchase and leave an item marked done.

## Pick your own colours

Click the gear in the title bar of any of the plugin's windows to open its
Settings window, then go to **Appearance**. There are six themes to start from,
Dark ledger being the one you get first, and you can change any colour. Changes
show at once and are still there after a restart. **Copy theme as text** and
**Paste theme** let you share one.

**Colour vision** swaps the good news, error and warning colours for ones that
stay easy to tell apart if you see red and green, or blue and yellow, differently.
It applies to every Luna plugin.

To keep a set of colours, type a name under **My themes** and save it. You can
load it again later, and Delete asks you to press it twice. **Open themes
folder** shows one file per theme, so you can send one to a friend or drop
theirs in. Saved themes sit in one folder shared by all Luna plugins, so a theme
you save here shows up in the others, and deleting it deletes it for all of them.
Themes you saved before are brought over the first time you start the plugin.

## What it won't do

What you own only comes off the bill if you tick Buy only what I lack. Without
it, Find prices asks for the full quantity of every ticked row, so untick what
you don't need. With it, your house still isn't counted, and an item whose count
isn't known yet is bought in full.

Retainers and the saddlebag can only be read while they're open, so the plugin
remembers what they held last time, per character. Open each retainer once.
Equipped and armoury items aren't counted. Your house works the same way. It's
read only while the Furnishings window is open and you're inside, so open
Furnishings once in each house. The yard and the outdoor storeroom aren't
counted.

The monster drop labels come from a list Teamcraft keeps, about 237 drops,
because the game's own data has none. Plenty of real drops show nothing, so a
blank doesn't mean the item isn't a drop.

Vendors aren't checked for access. Some need a quest or a rank first. A few
can't be matched to an NPC, so they don't show.

It works out the plans exactly. On a very large All data centers list that can
take about 30 seconds. If it isn't done by then it stops and shows the best
plans it found so far.

Prices use the cheapest listing of either quality, and it doesn't show which is
HQ.

Only the global client is supported. The China and Korea clients use different
data, and it hasn't been tried on them.

## Why the numbers can be a little off

Universalis is built from what other players upload, so a listing can be gone by
the time you get there. The profit line also assumes every finished item
sells at its price, which a slow market won't do.

## What you need

- Final Fantasy XIV on the global client, with Dalamud (API level 15).
- Artisan, to open Artisan lists. My shopping lists and Import / Export work
  without it.
- Lifestream, only for clickable world names.
- Allagan Tools, to open its craft lists. If it's installed, Retainers also
  shows the higher of its count and the plugin's own.
- An internet connection. Prices come from Universalis. When the plugin starts
  it also downloads the monster drop list from Teamcraft's public repository on
  GitHub. That request sends nothing about you. The plugin keeps a copy in its
  config folder and uses it if the next download fails 3 times. With no copy,
  you get no drop labels that session.

## Something not working right?

[Open an issue](https://github.com/LunaBelleElite/LunaShoppingList/issues) and
tell me what happened. I can't promise a fix by tomorrow, but I read every one.

Please send a support log with it. Click the gear in the title bar of the plugin's window, open the **Settings** tab, say
what went wrong in the box and press **Create support log**. You get a text file
with your versions, settings, lists, owned counts and the plugin's recent log.
Nothing is sent for you. Character and retainer names the plugin knows, your
computer user name and folder paths are replaced, but it can miss names, so read
it before you share it. That file is usually what turns "it broke" into something
I can chase down.

Would rather talk it through? Come find me on the
[LunaPrograms Discord](https://discord.gg/64Gg9qdgsT). The FF14 Plugins section
has a support channel for how-do-I questions and a bug-reports channel for
things that are actually broken. The luna-shopping-list channel is for chatting
about this plugin.

## Licence and credits

Luna Shopping List is free software under the GNU Affero General Public License
version 3, which you'll find in the `LICENSE` file. Copyright 2026
LunaBelleElite.

Prices come from [Universalis](https://universalis.app), a community-run market
board service. Thanks to the people who keep it running. The monster drop list
comes from Teamcraft's open repository, and thanks to its authors for sharing it.

Thanks to the authors of Artisan and Allagan Tools, including PunishXIV for
[Artisan](https://github.com/PunishXIV/Artisan). It gets Artisan's list names
through Artisan's plugin interface and reads the contents from Artisan's saved
config file. For export, it copies list text to your clipboard for you to import
into Artisan. With Allagan Tools it reads your craft lists and makes new ones
through Allagan Tools' plugin interface.

Teamcraft, Artisan and Allagan Tools are separate projects, and this isn't
affiliated with any of them. It isn't affiliated with or endorsed by Square Enix
either. Final Fantasy is a trademark of Square Enix.

It started from the SamplePlugin template the Dalamud authors publish.

// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Numerics;

namespace LunaPluginsLibrary.Tables;

/// <summary>Makes a per-frame outer size safe to hand to ImGui.</summary>
public static class TableOuterSize
{
    /// <summary>The size with every NaN, infinite or negative component made 0 (0 lets ImGui choose). Never throws.</summary>
    public static Vector2 Sanitise(Vector2 size) => new(Part(size.X), Part(size.Y));

    private static float Part(float v) => float.IsNaN(v) || float.IsInfinity(v) || v < 0f ? 0f : v;
}

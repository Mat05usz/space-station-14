using Robust.Shared.Configuration;

namespace Content.Shared._Starlight.CCVar;

public sealed partial class StarlightCCVars
{
    public static readonly CVarDef<int> MaxAutoAtmosLinkDistance =
        CVarDef.Create("mapping.atmos_autolink_dist", 10, CVar.SERVER | CVar.ARCHIVE);

    /// <summary>
    ///     The mapping editor's Favourites category: <c>kind:id</c> entries separated by <c>;</c>,
    ///     where kind is <c>entity</c>, <c>tile</c> or <c>decal</c>. Edited by right-clicking in the editor.
    /// </summary>
    public static readonly CVarDef<string> MappingEditorFavourites =
        CVarDef.Create("mapping.editor_favourites",
            "entity:WallSolid;entity:WallReinforced;entity:Window;entity:ReinforcedWindow;entity:Grille;" +
            "entity:Airlock;entity:AirlockGlass;entity:Firelock;" +
            "tile:Plating;tile:FloorSteel;tile:FloorWhite;tile:FloorDark;tile:Lattice;tile:Space;" +
            "entity:CableHV;entity:CableMV;entity:CableApcExtension;entity:APCBasic;entity:Poweredlight;" +
            "entity:GasPipeStraight;entity:GasVentPump;entity:GasVentScrubber;entity:AirAlarm;entity:FireAlarm",
            CVar.CLIENTONLY | CVar.ARCHIVE);

}

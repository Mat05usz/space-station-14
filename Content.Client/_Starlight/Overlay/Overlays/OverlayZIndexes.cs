namespace Content.Client._Starlight.Overlay.Overlays;

//order doesnt matter here, we just need them to be unique
public enum OverlayZIndexes
{
    Cyclorite = 10000, //starting index
    Xeno = 9999, //starting index
    NightVision,
    ThermalVisionEntityHighlight,
    ThermalVision,
    NullSpace,

    /// <summary>The mapping editor's marks, above everything else in the world. Keep this the highest.</summary>
    MappingMarks = int.MaxValue,
}

using System.Linq;
using Content.Shared._Starlight.CCVar;
using Content.Shared.Decals;
using Content.Shared.Maps;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._Starlight.Mapping;

/// <summary>
/// The prototypes in the mapping editor's Favourites category, in the order they were added.
/// Stored in the <see cref="StarlightCCVars.MappingEditorFavourites"/> client cvar.
/// </summary>
public sealed partial class MappingFavourites
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private const char Separator = ';';

    private readonly List<(Type Type, string Id)> _entries = new();

    public IReadOnlyList<(Type Type, string Id)> Entries => _entries;

    public MappingFavourites()
    {
        IoCManager.InjectDependencies(this);

        foreach (var entry in _cfg.GetCVar(StarlightCCVars.MappingEditorFavourites).Split(Separator, StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = entry.IndexOf(':');
            if (colon <= 0 || TypeFor(entry[..colon]) is not { } type)
                continue;

            var key = (type, entry[(colon + 1)..].Trim());
            if (!_entries.Contains(key))
                _entries.Add(key);
        }
    }

    /// <summary>Adds the prototype at the end. Returns false if it was already there or can't be a favourite.</summary>
    public bool Add(IPrototype prototype)
    {
        var key = (prototype.GetType(), prototype.ID);
        if (KindFor(key.Item1) == null || _entries.Contains(key))
            return false;

        _entries.Add(key);
        Save();
        return true;
    }

    /// <summary>Removes the prototype. Returns false if it wasn't a favourite.</summary>
    public bool Remove(IPrototype prototype)
    {
        if (!_entries.Remove((prototype.GetType(), prototype.ID)))
            return false;

        Save();
        return true;
    }

    private void Save()
    {
        var value = string.Join(Separator, _entries.Select(e => $"{KindFor(e.Type)}:{e.Id}"));
        _cfg.SetCVar(StarlightCCVars.MappingEditorFavourites, value);
        _cfg.SaveToFile();
    }

    private static Type? TypeFor(string kind) => kind.Trim() switch
    {
        "entity" => typeof(EntityPrototype),
        "tile" => typeof(ContentTileDefinition),
        "decal" => typeof(DecalPrototype),
        _ => null,
    };

    private static string? KindFor(Type type) => type switch
    {
        _ when type == typeof(EntityPrototype) => "entity",
        _ when type == typeof(ContentTileDefinition) => "tile",
        _ when type == typeof(DecalPrototype) => "decal",
        _ => null,
    };
}

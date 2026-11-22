using System.Numerics;
using Robust.Shared.Map;

namespace Content.Shared._Starlight.Mapping;

/// <summary>
/// Where the Select tool puts things: turned clockwise in quarter turns around the centre of a pivot tile, then moved
/// by a whole number of tiles. Shared so the client's preview matches what the server does.
/// </summary>
public static class MappingSelectionTransform
{
    /// <summary>Turns <paramref name="v"/> clockwise by <paramref name="turns"/> quarter turns.</summary>
    public static Vector2i Rotate(Vector2i v, int turns) => Normalize(turns) switch
    {
        1 => new Vector2i(v.Y, -v.X),
        2 => new Vector2i(-v.X, -v.Y),
        3 => new Vector2i(-v.Y, v.X),
        _ => v,
    };

    /// <inheritdoc cref="Rotate(Vector2i, int)"/>
    public static Vector2 Rotate(Vector2 v, int turns) => Normalize(turns) switch
    {
        1 => new Vector2(v.Y, -v.X),
        2 => new Vector2(-v.X, -v.Y),
        3 => new Vector2(-v.Y, v.X),
        _ => v,
    };

    /// <summary>Where the tile at <paramref name="indices"/> goes.</summary>
    public static Vector2i Tile(Vector2i indices, Vector2i pivot, int turns, Vector2i offset) =>
        pivot + Rotate(indices - pivot, turns) + offset;

    /// <summary>Where the grid-local point <paramref name="local"/> goes.</summary>
    public static Vector2 Point(Vector2 local, Vector2i pivot, int turns, Vector2i offset, float tileSize)
    {
        var centre = ((Vector2) pivot + new Vector2(0.5f)) * tileSize;
        return centre + Rotate(local - centre, turns) + (Vector2) offset * tileSize;
    }

    /// <summary>The selection's bounds after the move, in tiles (inclusive).</summary>
    public static (Vector2i Min, Vector2i Max) Bounds(Vector2i min, Vector2i max, Vector2i pivot, int turns, Vector2i offset)
    {
        var a = Tile(min, pivot, turns, offset);
        var b = Tile(max, pivot, turns, offset);
        return (Vector2i.ComponentMin(a, b), Vector2i.ComponentMax(a, b));
    }

    /// <summary>How much a rotation changes an entity's or decal's angle. Positive angles are anticlockwise.</summary>
    public static Angle TurnAngle(int turns) => Angle.FromDegrees(-90 * Normalize(turns));

    /// <summary>
    /// A tile's <see cref="Robust.Shared.Map.Tile.RotationMirroring"/> after turning it. Each step of the stored
    /// rotation is an anticlockwise quarter turn; the mirrored flag (4) stays as it is.
    /// </summary>
    public static byte RotateTile(byte rotationMirroring, int turns)
    {
        var mirrored = rotationMirroring & 4;
        var rotation = (rotationMirroring % 4 - Normalize(turns) + 4) % 4;
        return (byte) (mirrored | rotation);
    }

    /// <summary>Turns as 0 to 3.</summary>
    public static int Normalize(int turns) => (turns % 4 + 4) % 4;
}

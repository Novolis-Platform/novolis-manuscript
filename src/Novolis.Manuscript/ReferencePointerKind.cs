namespace Novolis.Manuscript;

/// <summary>Which reference folder a chapter pointer may enter.</summary>
public enum ReferencePointerKind
{
    /// <summary>A person sheet under <c>characters/</c>.</summary>
    Character,

    /// <summary>A star-system page under <c>places/systems/</c>, never a flythrough via.</summary>
    System,

    /// <summary>A place name: ship space, station, world, or site. Not a star.</summary>
    Location,
}

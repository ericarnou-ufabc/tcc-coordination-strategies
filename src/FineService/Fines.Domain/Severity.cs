namespace Fines.Domain;

/// <summary>Infraction severity per CTB art. 258 (ADR 0010, R5).</summary>
public enum Severity
{
    /// <summary>Leve.</summary>
    Light,

    /// <summary>Média.</summary>
    Medium,

    /// <summary>Grave.</summary>
    Serious,

    /// <summary>Gravíssima.</summary>
    VerySerious,
}

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Fines.Domain;

/// <summary>
/// Identity of a notice of infraction (auto de infração): issuing authority plus notice number
/// (ADR 0010, R1). The pair is the duplicate key of Step 1 (R4).
/// </summary>
public sealed partial record InfractionNotice
{
    private const int MaxAuthorityLength = 10;
    private const int MaxNumberLength = 20;

    private InfractionNotice(string issuingAuthority, string noticeNumber)
    {
        IssuingAuthority = issuingAuthority;
        NoticeNumber = noticeNumber;
    }

    /// <summary>Issuing authority code (órgão autuador), 1–10 chars of <c>[A-Z0-9]</c>.</summary>
    public string IssuingAuthority { get; }

    /// <summary>Notice number, 1–20 chars of <c>[A-Z0-9]</c>.</summary>
    public string NoticeNumber { get; }

    /// <summary>Trims, uppercases and validates both parts of the notice identity.</summary>
    public static bool TryCreate(
        string? issuingAuthority,
        string? noticeNumber,
        [NotNullWhen(true)] out InfractionNotice? notice)
    {
        notice = null;
        var authority = Normalize(issuingAuthority);
        var number = Normalize(noticeNumber);

        if (!IsValid(authority, MaxAuthorityLength) || !IsValid(number, MaxNumberLength))
        {
            return false;
        }

        notice = new InfractionNotice(authority, number);
        return true;
    }

    /// <summary>Whether <paramref name="issuingAuthority"/> is accepted by <see cref="TryCreate"/> (used by the intake validator).</summary>
    public static bool IsValidIssuingAuthority(string? issuingAuthority) =>
        IsValid(Normalize(issuingAuthority), MaxAuthorityLength);

    /// <summary>Whether <paramref name="noticeNumber"/> is accepted by <see cref="TryCreate"/> (used by the intake validator).</summary>
    public static bool IsValidNoticeNumber(string? noticeNumber) =>
        IsValid(Normalize(noticeNumber), MaxNumberLength);

    private static string Normalize(string? raw) => raw?.Trim().ToUpperInvariant() ?? string.Empty;

    private static bool IsValid(string value, int maxLength) =>
        value.Length <= maxLength && AlphanumericPattern().IsMatch(value);

    [GeneratedRegex(@"^[A-Z0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex AlphanumericPattern();
}

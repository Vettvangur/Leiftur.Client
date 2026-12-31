namespace Leiftur.Client;

/// <summary>Your own account. Reading it needs a key with the account:manage scope.</summary>
/// <param name="MonthlySpendLimit">The most the account may spend in a calendar month, or null for no limit.</param>
/// <param name="QuietHours">The hours when the account's marketing texts are held back, or null if they are not.</param>
/// <param name="Trial">Set while the account is a trial: it can only text its own number, a limited number of times.</param>
public sealed record AccountDto(
    Guid Id,
    string Name,
    bool IsActive,
    IReadOnlyList<string> AllowedCountries,
    decimal? MonthlySpendLimit,
    decimal SpentThisMonth,
    QuietHoursDto? QuietHours = null,
    TrialDto? Trial = null);

/// <summary>Marketing texts are not sent between Start and End; one asked for in that time goes out at End.</summary>
/// <param name="Start">HH:mm, on the clock of TimeZone.</param>
/// <param name="TimeZone">IANA name, e.g. "Atlantic/Reykjavik".</param>
public sealed record QuietHoursDto(string Start, string End, string TimeZone);

/// <summary>The limits on an account that signed itself up and has not been activated yet.</summary>
/// <param name="Number">The only number it can send to.</param>
/// <param name="MessagesLeft">Texts it can still send.</param>
public sealed record TrialDto(string Number, int MessagesLeft);

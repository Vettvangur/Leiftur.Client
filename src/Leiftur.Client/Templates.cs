namespace Leiftur.Client;

/// <summary>A stored message text with placeholders such as {{name}}.</summary>
/// <param name="Fields">The placeholder names used in the text.</param>
public sealed record TemplateDto(Guid Id, string Name, string Body, IReadOnlyList<string> Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>What a template looks like with the given values, and what it would cost in segments.</summary>
/// <param name="Missing">Placeholders that got no value and have no fallback. A send with these would be refused.</param>
public sealed record TemplatePreview(string Body, SmsEncoding Encoding, int Length, int Segments, IReadOnlyList<string> Missing);

/// <summary>A named list of people to send to.</summary>
/// <param name="Contacts">How many contacts are on the list.</param>
/// <param name="Unsubscribed">How many of them have unsubscribed and are not sent to.</param>
public sealed record ContactListDto(Guid Id, string Name, int Contacts, DateTimeOffset CreatedAt, int Unsubscribed = 0);

/// <summary>A contact to put on a list.</summary>
public sealed record ContactInput
{
    public required string Number { get; init; }

    /// <summary>Values for template placeholders, e.g. name.</summary>
    public IReadOnlyDictionary<string, string>? Data { get; init; }

    /// <summary>When this person agreed to get messages, if you know. Kept as your proof of consent.</summary>
    public DateTimeOffset? ConsentAt { get; init; }

    public ContactInput()
    {
    }

    /// <summary>For example <c>new ContactInput("7801512", ("name", "Anna"))</c>.</summary>
    [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
    public ContactInput(string number, params (string Name, string Value)[] data)
    {
        Number = number;
        Data = data.Length == 0 ? null : data.ToDictionary(d => d.Name, d => d.Value);
    }
}

/// <param name="Added">Numbers that were new to the list.</param>
/// <param name="Updated">Numbers already on the list, whose data was replaced.</param>
/// <param name="Invalid">Inputs that are not valid phone numbers, or whose data is not acceptable. Nothing was stored for these.</param>
/// <param name="Unsubscribed">Of the updated numbers, how many have unsubscribed and so are still not sent to.</param>
public sealed record AddContactsResponse(int Added, int Updated, IReadOnlyList<string> Invalid, int Unsubscribed = 0);

/// <summary>What to record about the consent of the contacts being added.</summary>
public sealed record AddContactsOptions
{
    /// <summary>Where the consent came from, in your own words, e.g. "checkout". Up to 100 characters.</summary>
    public string? ConsentSource { get; init; }

    /// <summary>The wording these people agreed to. Up to 1000 characters.</summary>
    public string? ConsentText { get; init; }

    /// <summary>
    /// Put people who had unsubscribed back on the list. Only for when they have asked again themselves:
    /// without this, a number that unsubscribed stays unsubscribed however often it is added.
    /// </summary>
    public bool Resubscribe { get; init; }
}

/// <param name="Number">Digits only, with country code, e.g. 3547801512.</param>
/// <param name="ConsentAt">When the person agreed to get messages, if known.</param>
/// <param name="ConsentSource">Where the consent came from: your own word for it, "form:&lt;id&gt;" for a sign-up form, or "shop:&lt;id&gt;" for a webshop.</param>
/// <param name="UnsubscribedAt">When the person took themselves off the list. They are not sent to.</param>
public sealed record ContactDto(
    string Number,
    string CountryCode,
    IReadOnlyDictionary<string, string> Data,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConsentAt = null,
    string? ConsentSource = null,
    string? ConsentText = null,
    DateTimeOffset? UnsubscribedAt = null);

/// <summary>How to read a contact file and what to record about consent.</summary>
public sealed record ImportContactsOptions
{
    /// <summary>True to check the file without storing anything. The answer says what importing it would do.</summary>
    public bool DryRun { get; init; }

    /// <summary>The heading of the phone number column, when it is not one the service recognises (number, phone, mobile, sími, …).</summary>
    public string? NumberColumn { get; init; }

    /// <summary>Where the consent came from, in your own words. Up to 100 characters.</summary>
    public string? ConsentSource { get; init; }

    /// <summary>The wording these people agreed to. Up to 1000 characters.</summary>
    public string? ConsentText { get; init; }

    /// <summary>Put people who had unsubscribed back on the list. Only for when they have asked again themselves.</summary>
    public bool Resubscribe { get; init; }
}

/// <summary>A line of an imported file that was not stored.</summary>
/// <param name="Line">The line in the file, counted from 1.</param>
/// <param name="Value">What the phone number column held on that line.</param>
/// <param name="Reason">Why the line was left out.</param>
public sealed record ImportProblem(int Line, string Value, string Reason);

/// <summary>What importing a file did, or with DryRun what it would do.</summary>
/// <param name="Rows">Lines in the file with a contact on them, not counting the headings.</param>
/// <param name="Duplicates">Lines whose number appears again further down the file. The last line for a number is the one used.</param>
/// <param name="Unsubscribed">Of the updated numbers, how many have unsubscribed and so are still not sent to.</param>
/// <param name="InvalidCount">Lines that were left out.</param>
/// <param name="Invalid">The first 100 of those lines, each with the reason.</param>
/// <param name="NumberColumn">The heading of the column the phone numbers were read from. Null for a file with no headings.</param>
/// <param name="Fields">The placeholder names the other columns are stored under, e.g. "first_name" for a column headed "First name".</param>
public sealed record ImportContactsResponse(
    bool DryRun,
    int Rows,
    int Added,
    int Updated,
    int Duplicates,
    int Unsubscribed,
    int InvalidCount,
    IReadOnlyList<ImportProblem> Invalid,
    string? NumberColumn,
    string? ConsentColumn,
    IReadOnlyList<string> Fields);

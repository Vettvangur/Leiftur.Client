using System.Text.Json.Serialization;

namespace Leiftur.Client;

/// <summary>Lifecycle state of a single SMS.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MessageStatus>))]
public enum MessageStatus
{
    /// <summary>Accepted, waiting for its scheduled send time.</summary>
    Scheduled = 0,
    /// <summary>Accepted, waiting to be handed to the carrier.</summary>
    Queued = 1,
    /// <summary>Currently being submitted to the carrier.</summary>
    Sending = 2,
    /// <summary>Handed to the carrier; no delivery receipt yet.</summary>
    Sent = 3,
    /// <summary>Delivered to the handset.</summary>
    Delivered = 4,
    /// <summary>Permanently failed.</summary>
    Failed = 5,
    /// <summary>Cancelled before it was sent.</summary>
    Cancelled = 6,
    /// <summary>Submission outcome could not be determined (e.g. carrier timeout). Not retried automatically.</summary>
    Unknown = 7,
}

/// <summary>What a price is charged per.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BillingUnit>))]
public enum BillingUnit
{
    /// <summary>Per segment: a long message, or one with Icelandic letters, counts as several.</summary>
    Segment = 0,
    /// <summary>Per message, however many segments it takes.</summary>
    Message = 1,
}

[JsonConverter(typeof(JsonStringEnumConverter<SmsEncoding>))]
public enum SmsEncoding
{
    Gsm7 = 0,
    Ucs2 = 1,
}

/// <summary>
/// Request to send an SMS to one or more recipients, now or at a scheduled time.
/// Say who it goes to with exactly one of <see cref="To"/>, <see cref="Recipients"/> or
/// <see cref="ContactListId"/>, and what it says with either <see cref="Body"/> or <see cref="TemplateId"/>.
/// </summary>
public sealed record SendSmsRequest
{
    /// <summary>Approved sender name (max 11 letters/digits) or number.</summary>
    public required string From { get; init; }

    /// <summary>Recipient numbers. Icelandic local numbers or international format. Max 10,000 per request.</summary>
    public IReadOnlyList<string>? To { get; init; }

    /// <summary>
    /// The text. When the request also has <see cref="Data"/>, <see cref="Recipients"/> or
    /// <see cref="ContactListId"/>, placeholders such as {{name}} in it are filled in for each recipient.
    /// </summary>
    public string? Body { get; init; }

    /// <summary>A stored template to use as the text, instead of <see cref="Body"/>.</summary>
    public Guid? TemplateId { get; init; }

    /// <summary>Recipients with their own values for the placeholders. Max 10,000 per request.</summary>
    public IReadOnlyList<SendRecipient>? Recipients { get; init; }

    /// <summary>Send to everyone on a contact list, using each contact's stored values for the placeholders.</summary>
    public Guid? ContactListId { get; init; }

    /// <summary>Placeholder values that apply to every recipient. A recipient's own value for the same name wins.</summary>
    public IReadOnlyDictionary<string, string>? Data { get; init; }

    /// <summary>Free-form billing reference (e.g. customer or campaign id). Shown in reports and usable as a grouping key.</summary>
    public string? Reference { get; init; }

    /// <summary>Optional labels for filtering and reporting.</summary>
    public IReadOnlyList<string>? Tags { get; init; }

    /// <summary>When to send. Null or a time in the past sends immediately.</summary>
    public DateTimeOffset? ScheduledAt { get; init; }

    /// <summary>Project (sub-account) to bill. Defaults to the project bound to the API key.</summary>
    public Guid? ProjectId { get; init; }

    /// <summary>
    /// Up to 10 key/value pairs of your own that are stored with each message and returned with it, also in
    /// webhook events. Keys up to 40 characters, values up to 200.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }

    /// <summary>
    /// True to replace every web address in the text with a short link per recipient that counts the click
    /// and sends the person on. Needed for a batch's "after a click" revenue figures.
    /// </summary>
    public bool? TrackLinks { get; init; }
}

/// <summary>One recipient and the values for the placeholders in the text.</summary>
public sealed record SendRecipient
{
    public required string To { get; init; }
    public IReadOnlyDictionary<string, string>? Data { get; init; }

    public SendRecipient()
    {
    }

    /// <summary>For example <c>new SendRecipient("7801512", ("name", "Anna"), ("order", "1001"))</c>.</summary>
    [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
    public SendRecipient(string to, params (string Name, string Value)[] data)
    {
        To = to;
        Data = data.Length == 0 ? null : data.ToDictionary(d => d.Name, d => d.Value);
    }
}

public sealed record SendSmsResponse
{
    public required Guid BatchId { get; init; }
    public required DateTimeOffset? ScheduledAt { get; init; }
    public required int TotalMessages { get; init; }
    public required int TotalSegments { get; init; }
    public required decimal EstimatedPrice { get; init; }
    public required string Currency { get; init; }
    public required IReadOnlyList<AcceptedMessage> Messages { get; init; }

    /// <summary>True when this response was replayed for a repeated Idempotency-Key.</summary>
    public bool Replayed { get; init; }

    /// <summary>Recipients that were left out because they are on your suppression list. Not sent, not billed.</summary>
    public IReadOnlyList<string> Suppressed { get; init; } = [];

    /// <summary>Contacts on the list that were left out because they have unsubscribed from it.</summary>
    public int Unsubscribed { get; init; }

    /// <summary>
    /// True when this is a marketing send that would have gone out during quiet hours (21:00 to 09:00) and
    /// was put off until they end. <see cref="ScheduledAt"/> then says when it goes out.
    /// </summary>
    public bool HeldForQuietHours { get; init; }

    /// <summary>
    /// When the last message is expected to have gone out, at the earliest. Other sends going out at the
    /// same time make it later. Null on a replayed answer.
    /// </summary>
    public DateTimeOffset? EstimatedFinishAt { get; init; }
}

/// <summary>What a send would be, without sending it.</summary>
/// <param name="Unsubscribed">Contacts on the list that would be left out because they have unsubscribed.</param>
/// <param name="Suppressed">Recipients that would be left out because they are on the suppression list.</param>
/// <param name="SampleBody">The text the first recipient would get. Links in it are examples and lead nowhere.</param>
/// <param name="ScheduledAt">When the send would go out, if not at once.</param>
/// <param name="HeldForQuietHours">True when the send would be put off until quiet hours end, which is then the time in ScheduledAt.</param>
/// <param name="EstimatedFinishAt">When the last message would be expected to have gone out, at the earliest. A personal text to a large list takes hours.</param>
public sealed record SendPreview(
    int TotalMessages,
    int TotalSegments,
    decimal EstimatedPrice,
    string Currency,
    int Unsubscribed,
    int Suppressed,
    string SampleBody,
    DateTimeOffset? ScheduledAt = null,
    bool HeldForQuietHours = false,
    DateTimeOffset? EstimatedFinishAt = null);

public sealed record AcceptedMessage(Guid Id, string To, string CountryCode, int Segments, MessageStatus Status);

public sealed record MessageDto
{
    public required Guid Id { get; init; }
    public required Guid BatchId { get; init; }
    public Guid? ProjectId { get; init; }
    public required string From { get; init; }
    public required string To { get; init; }
    public required string CountryCode { get; init; }
    public required string Body { get; init; }
    public required SmsEncoding Encoding { get; init; }
    public required int Segments { get; init; }
    public required MessageStatus Status { get; init; }
    public string? Reference { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    /// <summary>The key/value pairs given when the message was sent.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();
    public required decimal UnitPrice { get; init; }
    public required decimal Price { get; init; }
    public required string Currency { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ScheduledAt { get; init; }
    public DateTimeOffset? SentAt { get; init; }
    public DateTimeOffset? DeliveredAt { get; init; }
    public DateTimeOffset? FailedAt { get; init; }
    public string? Error { get; init; }
}

public sealed record BatchDto
{
    public required Guid Id { get; init; }
    public Guid? ProjectId { get; init; }
    public required string From { get; init; }
    public string? Reference { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ScheduledAt { get; init; }
    public required int TotalMessages { get; init; }
    /// <summary>Number of messages per status.</summary>
    public required IReadOnlyDictionary<MessageStatus, int> Counts { get; init; }
    /// <summary>The contact list the batch was sent to, if it was sent to one.</summary>
    public Guid? ContactListId { get; init; }
    public Guid? TemplateId { get; init; }
    public int TotalSegments { get; init; }
    public decimal EstimatedPrice { get; init; }
    public string? Currency { get; init; }
    /// <summary>Recipients who opened at least one tracked link.</summary>
    public int Clicked { get; init; }
    /// <summary>Recipients who unsubscribed through the link in this batch.</summary>
    public int Unsubscribed { get; init; }
    /// <summary>Orders from connected webshops that are credited to this batch. See <see cref="Revenue"/>.</summary>
    public int Orders { get; init; }
    /// <summary>What those orders came to, one entry per currency. Empty when no order followed the batch.</summary>
    public IReadOnlyList<BatchRevenue> Revenue { get; init; } = [];
}

/// <summary>
/// The orders credited to a batch, in one currency. An order is credited to the last marketing text its
/// buyer was sent before ordering, when that was within five days.
/// </summary>
/// <param name="OrdersAfterClick">Of those, the orders whose buyer had opened a tracked link in the text first.</param>
public sealed record BatchRevenue(string Currency, int Orders, decimal Amount, int OrdersAfterClick, decimal AmountAfterClick);

/// <summary>How one tracked link in a batch has done.</summary>
/// <param name="Sent">Messages the link went out in.</param>
/// <param name="Clicked">Recipients who opened it at least once.</param>
/// <param name="Clicks">Times it was opened in all.</param>
public sealed record LinkStats(string Url, int Sent, int Clicked, int Clicks);

/// <summary>Which batches to list.</summary>
public sealed record BatchQuery
{
    /// <summary>Only sends to this contact list.</summary>
    public Guid? ContactListId { get; init; }
    public string? Reference { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed record CancelBatchResponse(Guid BatchId, int Cancelled);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

[JsonConverter(typeof(JsonStringEnumConverter<UsageGroupBy>))]
public enum UsageGroupBy
{
    Country,
    Project,
    Reference,
    Day,
    Month,
}

public sealed record UsageRow
{
    /// <summary>Country code, project id, reference, or date depending on the grouping.</summary>
    public required string Key { get; init; }
    public required string Currency { get; init; }
    public required int Messages { get; init; }
    public required int Segments { get; init; }
    public required int Delivered { get; init; }
    public required int Failed { get; init; }
    public required decimal Amount { get; init; }
}

public sealed record UsageReport(DateTimeOffset From, DateTimeOffset To, UsageGroupBy GroupBy, IReadOnlyList<UsageRow> Rows);

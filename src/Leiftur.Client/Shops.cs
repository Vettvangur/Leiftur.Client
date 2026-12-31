using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Leiftur.Client;

/// <summary>The system a webshop runs on, which decides how its events are read.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ShopPlatform>))]
public enum ShopPlatform
{
    Shopify,
    WooCommerce,
    /// <summary>Any other shop, Ekom included, that posts events in Leiftur's own format. See <see cref="ShopEventSender"/>.</summary>
    Custom,
}

public sealed record CreateShopConnectionRequest
{
    public required ShopPlatform Platform { get; init; }
    /// <summary>Your own name for the shop, e.g. "acme.is". Up to 100 characters.</summary>
    public required string Name { get; init; }
    /// <summary>The contact list buyers who agreed to SMS are added to. Leave out to only record orders.</summary>
    public Guid? ListId { get; init; }
    /// <summary>
    /// The secret the shop signs its events with. Required for Shopify, where the shop decides it. For
    /// WooCommerce and Custom it can be left out: one is made and returned once.
    /// </summary>
    public string? Secret { get; init; }
    /// <summary>The wording buyers agree to at checkout. Stored with every contact the shop adds.</summary>
    public string? ConsentText { get; init; }
    /// <summary>WooCommerce only: the meta_data key the checkout's SMS consent box is stored under.</summary>
    public string? ConsentMetaKey { get; init; }
}

/// <summary>Only what is given is changed.</summary>
public sealed record UpdateShopConnectionRequest
{
    public string? Name { get; init; }
    public Guid? ListId { get; init; }
    /// <summary>True to stop adding buyers to a list. Orders are still recorded.</summary>
    public bool? ClearList { get; init; }
    /// <summary>A new signing secret, when it has been changed in the shop.</summary>
    public string? Secret { get; init; }
    public string? ConsentText { get; init; }
    public string? ConsentMetaKey { get; init; }
    /// <summary>False to stop taking events from the shop without deleting the connection.</summary>
    public bool? IsActive { get; init; }
}

/// <param name="Url">The address to enter in the shop as the place its webhooks are sent.</param>
/// <param name="SecretHint">The last four characters of the signing secret.</param>
/// <param name="Secret">The signing secret. Only in the answer to creating the connection, and only when Leiftur made it. Store it: it is not shown again.</param>
/// <param name="Contacts">People this shop has added to the list.</param>
/// <param name="Orders">Orders this shop has reported.</param>
/// <param name="LastEventAt">When the shop last sent an event that was accepted.</param>
/// <param name="LastError">Why the most recent event was turned away, if it was.</param>
public sealed record ShopConnectionDto(
    Guid Id,
    ShopPlatform Platform,
    string Name,
    Guid? ListId,
    string? Url,
    string SecretHint,
    string? ConsentText,
    string? ConsentMetaKey,
    bool IsActive,
    int Contacts,
    int Orders,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastEventAt,
    string? LastError,
    string? Secret = null);

/// <param name="ExternalId">The shop's own id for the order.</param>
/// <param name="Phone">The buyer's number, when the order had a usable one.</param>
/// <param name="AttributedBatchId">The send this order is credited to: the last marketing text the buyer was sent before ordering. Null if none.</param>
/// <param name="AfterClick">The buyer had opened a tracked link in that text before ordering.</param>
public sealed record ShopOrderDto(
    Guid Id,
    string ExternalId,
    string? Number,
    string? Phone,
    decimal Total,
    string Currency,
    DateTimeOffset PlacedAt,
    DateTimeOffset ReceivedAt,
    Guid? AttributedBatchId = null,
    bool AfterClick = false);

/// <summary>What sets an automation off.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ShopTrigger>))]
public enum ShopTrigger
{
    /// <summary>The shop added the person to its contact list for the first time.</summary>
    Subscribed,
    /// <summary>The shop reported a new order from someone on its contact list.</summary>
    OrderPlaced,
    /// <summary>The person's orders in the shop have reached an amount in total. Happens once per person.</summary>
    SpentOver,
}

/// <summary>A text a webshop sets off by itself.</summary>
public sealed record SaveShopAutomationRequest
{
    public required string Name { get; init; }
    public required ShopTrigger Trigger { get; init; }
    /// <summary>For SpentOver: the total, in the currency of the shop's orders, at which the text is sent.</summary>
    public decimal? Threshold { get; init; }
    /// <summary>Approved sender name.</summary>
    public required string From { get; init; }
    /// <summary>
    /// The text. Placeholders: {{first_name}}, {{last_name}}, {{email}}, and for order triggers
    /// {{order_number}} and {{order_total}}. Give a fallback, as in {{first_name|vinur}}, for anything a buyer
    /// may not have. {{unsubscribe}} becomes the person's own unsubscribe link.
    /// </summary>
    public string? Body { get; init; }
    /// <summary>A stored template to use in place of Body.</summary>
    public Guid? TemplateId { get; init; }
    /// <summary>False to keep the automation without it sending anything. On by default.</summary>
    public bool? IsActive { get; init; }
}

/// <param name="Sent">Texts this automation has sent.</param>
/// <param name="LastError">Why its most recent text was not sent, if it was not.</param>
public sealed record ShopAutomationDto(
    Guid Id,
    string Name,
    ShopTrigger Trigger,
    decimal? Threshold,
    string From,
    string? Body,
    Guid? TemplateId,
    bool IsActive,
    int Sent,
    DateTimeOffset? LastSentAt,
    string? LastError,
    DateTimeOffset CreatedAt);

/// <summary>
/// One thing a shop tells Leiftur, in Leiftur's own format: who the customer is, whether they agreed to SMS,
/// and what they ordered. For shops connected with <see cref="ShopPlatform.Custom"/>.
/// </summary>
public sealed record ShopEvent
{
    /// <summary>The customer's mobile number, as typed or in international format.</summary>
    public required string Phone { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? Email { get; init; }
    /// <summary>True when the person agreed to marketing by SMS, false when they have withdrawn, null to say nothing either way.</summary>
    public bool? SmsConsent { get; init; }
    /// <summary>When they agreed, if known.</summary>
    public DateTimeOffset? ConsentAt { get; init; }
    public ShopEventOrder? Order { get; init; }
}

/// <param name="Id">Your own id for the order. The same order sent again replaces what was stored.</param>
/// <param name="Number">The number the buyer sees.</param>
public sealed record ShopEventOrder(string Id, decimal Total, string Currency, DateTimeOffset PlacedAt, string? Number = null);

/// <summary>
/// Posts events from a shop that has no webhooks of its own, such as an Ekom site, to its Leiftur connection.
/// It uses the connection's address and signing secret, not an API key. Call it when a checkout completes,
/// for example from a handler of Ekom's CheckoutEvents.CompleteCheckoutAsync.
/// </summary>
public sealed class ShopEventSender(HttpClient http)
{
    /// <summary>The header the signature travels in.</summary>
    public const string SignatureHeader = "X-Leiftur-Signature";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The signature of a body: HMAC-SHA256 of it, exactly as sent, keyed with the secret, in base64.</summary>
    public static string Sign(string secret, ReadOnlySpan<byte> body) =>
        Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));

    /// <summary>
    /// Sends one event. Safe to repeat: an order sent again replaces itself, and a person is added once.
    /// Throws <see cref="LeifturApiException"/> when the connection refuses it, for example for a wrong secret.
    /// </summary>
    /// <param name="url">The connection's address, as returned when it was created.</param>
    /// <param name="secret">The connection's signing secret.</param>
    public async Task SendAsync(Uri url, string secret, ShopEvent shopEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        ArgumentNullException.ThrowIfNull(shopEvent);

        // Signed over the bytes that are sent, so the two cannot differ.
        var body = JsonSerializer.SerializeToUtf8Bytes(shopEvent, Json);
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add(SignatureHeader, Sign(secret, body));

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) return;
        throw new LeifturApiException(response.StatusCode, response.StatusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized => "The shop connection refused the event: the signing secret does not match.",
            System.Net.HttpStatusCode.NotFound => "There is no such shop connection, or it is switched off.",
            _ => $"The shop connection answered {(int)response.StatusCode}.",
        }, []);
    }
}

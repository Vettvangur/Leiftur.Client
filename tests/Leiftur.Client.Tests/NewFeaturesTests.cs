using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Leiftur.Client.Tests;

public class NewFeaturesTests
{
    private sealed record Seen(HttpMethod Method, string PathAndQuery, string? Authorization, string? ContentType, string? Signature, byte[]? Body)
    {
        public string? Text => Body is null ? null : Encoding.UTF8.GetString(Body);
    }

    private sealed class StubHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new Seen(
                request.Method,
                request.RequestUri!.PathAndQuery,
                request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.MediaType,
                request.Headers.TryGetValues(ShopEventSender.SignatureHeader, out var values) ? values.Single() : null,
                request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken)));
            return respond(Requests.Count);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (LeifturClient Client, StubHandler Handler) Create(Func<int, HttpResponseMessage> respond, int maxRetries = 2)
    {
        var handler = new StubHandler(respond);
        return (new LeifturClient(new HttpClient(handler), new LeifturClientOptions { BaseAddress = new Uri("https://api.example.test/"), ApiKey = "lf_test_key", MaxRetries = maxRetries }), handler);
    }

    private static readonly Guid ListId = Guid.Parse("019a9e11-0000-7000-8000-000000000001");
    private static readonly Guid BatchId = Guid.Parse("019a9d2e-6f3b-7c41-9a55-0d1f6c2b8e10");
    private static readonly Guid ShopId = Guid.Parse("019b2c40-0000-7000-8000-000000000002");
    private static readonly Guid AutomationId = Guid.Parse("019b2c41-0000-7000-8000-000000000003");

    [Fact]
    public async Task A_preview_says_what_a_send_would_cost_whether_it_waits_and_when_it_finishes()
    {
        var (client, handler) = Create(_ => Json(HttpStatusCode.OK, """
            { "totalMessages": 248, "totalSegments": 496, "estimatedPrice": 2976, "currency": "ISK", "unsubscribed": 3, "suppressed": 1,
              "sampleBody": "Hæ Anna. Afskrá: https://api.leiftur.is/l/Xk3mPq7RtB", "scheduledAt": "2026-12-02T09:00:00+00:00",
              "heldForQuietHours": true, "estimatedFinishAt": "2026-12-02T09:00:50+00:00" }
            """));

        var preview = await client.PreviewSendAsync(new SendSmsRequest { From = "Acme", ContactListId = ListId, Body = "Hæ {{name|vinur}}. Afskrá: {{unsubscribe}}", TrackLinks = true });

        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Post, "/v1/messages/preview", "Bearer lf_test_key"), (request.Method, request.PathAndQuery, request.Authorization));
        using var sent = JsonDocument.Parse(request.Text!);
        Assert.True(sent.RootElement.GetProperty("trackLinks").GetBoolean());
        Assert.Equal((248, 2976m, 3, 1, true), (preview.TotalMessages, preview.EstimatedPrice, preview.Unsubscribed, preview.Suppressed, preview.HeldForQuietHours));
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero), preview.ScheduledAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 9, 0, 50, TimeSpan.Zero), preview.EstimatedFinishAt);
    }

    [Fact]
    public async Task The_answer_to_a_send_carries_the_hold_the_finish_time_and_who_was_left_out()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.Accepted, """
            { "batchId": "019a9d2e-6f3b-7c41-9a55-0d1f6c2b8e10", "scheduledAt": "2026-12-02T09:00:00+00:00", "totalMessages": 1, "totalSegments": 1,
              "estimatedPrice": 6, "currency": "ISK", "messages": [], "replayed": false, "unsubscribed": 2,
              "heldForQuietHours": true, "estimatedFinishAt": "2026-12-02T09:00:01+00:00" }
            """));

        var accepted = await client.SendAsync(new SendSmsRequest { From = "Acme", ContactListId = ListId, Body = "Tilboð" });

        Assert.Equal((2, true, new DateTimeOffset(2026, 12, 2, 9, 0, 1, TimeSpan.Zero)), (accepted.Unsubscribed, accepted.HeldForQuietHours, accepted.EstimatedFinishAt));
    }

    [Fact]
    public async Task Batches_are_listed_with_their_clicks_orders_and_revenue()
    {
        var (client, handler) = Create(n => n switch
        {
            1 => Json(HttpStatusCode.OK, """
                { "items": [ { "id": "019a9d2e-6f3b-7c41-9a55-0d1f6c2b8e10", "from": "Acme", "createdAt": "2026-12-01T10:00:00+00:00", "totalMessages": 1200,
                               "counts": { "Delivered": 1190, "Failed": 10 }, "contactListId": "019a9e11-0000-7000-8000-000000000001",
                               "totalSegments": 1200, "estimatedPrice": 7200, "currency": "ISK", "clicked": 96, "unsubscribed": 4, "orders": 41,
                               "revenue": [ { "currency": "ISK", "orders": 41, "amount": 612900, "ordersAfterClick": 29, "amountAfterClick": 448300 } ] } ],
                  "page": 1, "pageSize": 20, "total": 1 }
                """),
            2 => Json(HttpStatusCode.OK, """[ { "url": "https://acme.is/sale", "sent": 1200, "clicked": 96, "clicks": 131 } ]"""),
            _ => Json(HttpStatusCode.OK, """
                { "items": [ { "id": "019b3000-0000-7000-8000-000000000009", "externalId": "R-1", "number": "#1001", "phone": "3547801512", "total": 12900,
                               "currency": "ISK", "placedAt": "2026-12-01T11:00:00+00:00", "receivedAt": "2026-12-01T11:00:02+00:00",
                               "attributedBatchId": "019a9d2e-6f3b-7c41-9a55-0d1f6c2b8e10", "afterClick": true } ],
                  "page": 2, "pageSize": 10, "total": 41 }
                """),
        });

        var batches = await client.ListBatchesAsync(new BatchQuery { ContactListId = ListId, Reference = "sale november", PageSize = 20 });
        var links = await client.ListBatchLinksAsync(BatchId);
        var orders = await client.ListBatchOrdersAsync(BatchId, page: 2, pageSize: 10);

        Assert.Equal($"/v1/batches?page=1&pageSize=20&contactListId={ListId}&reference=sale%20november", handler.Requests[0].PathAndQuery);
        Assert.Equal($"/v1/batches/{BatchId}/links", handler.Requests[1].PathAndQuery);
        Assert.Equal($"/v1/batches/{BatchId}/orders?page=2&pageSize=10", handler.Requests[2].PathAndQuery);

        var batch = Assert.Single(batches.Items);
        Assert.Equal((ListId, 7200m, 96, 4, 41), (batch.ContactListId, batch.EstimatedPrice, batch.Clicked, batch.Unsubscribed, batch.Orders));
        Assert.Equal(new BatchRevenue("ISK", 41, 612900m, 29, 448300m), Assert.Single(batch.Revenue));
        Assert.Equal(new LinkStats("https://acme.is/sale", 1200, 96, 131), Assert.Single(links));
        var order = Assert.Single(orders.Items);
        Assert.Equal(("R-1", "#1001", 12900m, BatchId, true, 41), (order.ExternalId, order.Number, order.Total, order.AttributedBatchId, order.AfterClick, orders.Total));
    }

    [Fact]
    public async Task A_batch_from_an_older_api_without_the_new_fields_still_reads()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.OK, """
            { "id": "019a9d2e-6f3b-7c41-9a55-0d1f6c2b8e10", "from": "Acme", "createdAt": "2026-12-01T10:00:00+00:00", "totalMessages": 2, "counts": { "Sent": 2 } }
            """));

        var batch = await client.GetBatchAsync(BatchId);

        Assert.Equal((0, 0), (batch!.Orders, batch.Revenue.Count));
        Assert.Null(batch.ContactListId);
    }

    [Fact]
    public async Task The_account_shows_quiet_hours_and_a_trials_limits()
    {
        var (client, handler) = Create(_ => Json(HttpStatusCode.OK, """
            { "id": "019a9d20-0000-7000-8000-000000000004", "name": "Acme ehf.", "isActive": true, "allowedCountries": ["IS"], "monthlySpendLimit": null, "spentThisMonth": 0,
              "quietHours": { "start": "21:00", "end": "09:00", "timeZone": "Atlantic/Reykjavik" }, "trial": { "number": "3547801512", "messagesLeft": 17 } }
            """));

        var account = await client.GetAccountAsync();

        Assert.Equal("/v1/account", Assert.Single(handler.Requests).PathAndQuery);
        Assert.Equal(new QuietHoursDto("21:00", "09:00", "Atlantic/Reykjavik"), account.QuietHours);
        Assert.Equal(new TrialDto("3547801512", 17), account.Trial);
        Assert.Null(account.MonthlySpendLimit);
    }

    [Fact]
    public async Task Contacts_are_added_with_their_consent_and_read_back_with_it()
    {
        var (client, handler) = Create(n => n == 1
            ? Json(HttpStatusCode.OK, """{ "added": 1, "updated": 1, "invalid": [], "unsubscribed": 1 }""")
            : Json(HttpStatusCode.OK, """
                { "items": [ { "number": "3547801512", "countryCode": "IS", "data": { "name": "Anna" }, "createdAt": "2026-11-30T10:00:00+00:00",
                               "consentAt": "2026-11-29T12:00:00+00:00", "consentSource": "checkout", "consentText": "I agree.", "unsubscribedAt": "2026-12-01T08:00:00+00:00" } ],
                  "page": 1, "pageSize": 100, "total": 1 }
                """));
        var agreed = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

        var added = await client.AddContactsAsync(ListId, [new ContactInput("7801512", ("name", "Anna")) { ConsentAt = agreed }, new ContactInput("7801513")],
            new AddContactsOptions { ConsentSource = "checkout", ConsentText = "I agree." });
        var unsubscribed = await client.ListContactsAsync(ListId, unsubscribed: true);

        using var sent = JsonDocument.Parse(handler.Requests[0].Text!);
        Assert.Equal(("checkout", "I agree.", false), (sent.RootElement.GetProperty("consentSource").GetString(), sent.RootElement.GetProperty("consentText").GetString(), sent.RootElement.GetProperty("resubscribe").GetBoolean()));
        Assert.Equal(agreed, sent.RootElement.GetProperty("contacts")[0].GetProperty("consentAt").GetDateTimeOffset());
        Assert.Equal((1, 1, 1), (added.Added, added.Updated, added.Unsubscribed));

        Assert.Equal($"/v1/lists/{ListId}/contacts?unsubscribed=true&page=1&pageSize=100", handler.Requests[1].PathAndQuery);
        var contact = Assert.Single(unsubscribed.Items);
        Assert.Equal((agreed, "checkout", "I agree."), (contact.ConsentAt, contact.ConsentSource, contact.ConsentText));
        Assert.NotNull(contact.UnsubscribedAt);
    }

    [Fact]
    public async Task A_contact_file_is_sent_as_it_is_and_the_check_is_read()
    {
        var (client, handler) = Create(n => n == 1
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Json(HttpStatusCode.OK, """
                { "dryRun": true, "rows": 3, "added": 2, "updated": 0, "duplicates": 0, "unsubscribed": 0, "invalidCount": 1,
                  "invalid": [ { "line": 4, "value": "12", "reason": "Not a valid phone number." } ],
                  "numberColumn": "Sími", "consentColumn": null, "fields": ["nafn", "borg"] }
                """));
        var file = Encoding.UTF8.GetBytes("Sími;Nafn;Borg\n7801512;Anna;Reykjavík\n+354 780 1513;Jón;Akureyri\n12;Enginn;\n");
        using var stream = new MemoryStream(file);

        var check = await client.ImportContactsAsync(ListId, stream, new ImportContactsOptions { DryRun = true, NumberColumn = "Sími", ConsentSource = "paper form", ConsentText = "Ég samþykki." });

        // The first attempt failed and the second carried the whole file again, not what was left of the stream.
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r =>
        {
            Assert.Equal((HttpMethod.Post, "text/csv"), (r.Method, r.ContentType));
            Assert.Equal(file, r.Body);
            Assert.Equal($"/v1/lists/{ListId}/contacts/import?dryRun=true&numberColumn=S%C3%ADmi&consentSource=paper%20form&consentText=%C3%89g%20sam%C3%BEykki.", r.PathAndQuery);
        });
        Assert.Equal((true, 3, 2, 1, "Sími"), (check.DryRun, check.Rows, check.Added, check.InvalidCount, check.NumberColumn));
        Assert.Equal(new ImportProblem(4, "12", "Not a valid phone number."), Assert.Single(check.Invalid));
        Assert.Equal(["nafn", "borg"], check.Fields);

        // Without options, nothing is added to the address.
        var (plain, plainHandler) = Create(_ => Json(HttpStatusCode.OK, """{ "dryRun": false, "rows": 1, "added": 1, "updated": 0, "duplicates": 0, "unsubscribed": 0, "invalidCount": 0, "invalid": [], "numberColumn": null, "consentColumn": null, "fields": [] }"""));
        await plain.ImportContactsAsync(ListId, new MemoryStream(Encoding.UTF8.GetBytes("7801512\n")));
        Assert.Equal($"/v1/lists/{ListId}/contacts/import", Assert.Single(plainHandler.Requests).PathAndQuery);
    }

    private const string Shop = """
        { "id": "019b2c40-0000-7000-8000-000000000002", "platform": "WooCommerce", "name": "acme.is", "listId": "019a9e11-0000-7000-8000-000000000001",
          "url": "https://api.leiftur.is/v1/shops/019b2c40-0000-7000-8000-000000000002/events", "secretHint": "9f3a", "consentText": "Ég samþykki.",
          "consentMetaKey": "sms_optin", "isActive": true, "contacts": 12, "orders": 40, "createdAt": "2026-12-01T10:00:00+00:00",
          "lastEventAt": "2026-12-01T12:00:00+00:00", "lastError": null, "secret": "lfs_5d0c9f3a" }
        """;

    [Fact]
    public async Task A_webshop_is_connected_read_changed_and_disconnected()
    {
        var (client, handler) = Create(n => n switch
        {
            1 => Json(HttpStatusCode.Created, Shop),
            2 => Json(HttpStatusCode.OK, "[" + Shop + "]"),
            3 => Json(HttpStatusCode.OK, Shop),
            4 => new HttpResponseMessage(HttpStatusCode.NotFound),
            5 => Json(HttpStatusCode.OK, Shop),
            6 => Json(HttpStatusCode.OK, """{ "items": [], "page": 1, "pageSize": 100, "total": 0 }"""),
            _ => new HttpResponseMessage(HttpStatusCode.NoContent),
        });

        var created = await client.CreateShopConnectionAsync(new CreateShopConnectionRequest { Platform = ShopPlatform.WooCommerce, Name = "acme.is", ListId = ListId, ConsentMetaKey = "sms_optin" });
        var all = await client.ListShopConnectionsAsync();
        var one = await client.GetShopConnectionAsync(ShopId);
        var missing = await client.GetShopConnectionAsync(Guid.NewGuid());
        await client.UpdateShopConnectionAsync(ShopId, new UpdateShopConnectionRequest { IsActive = false });
        await client.ListShopOrdersAsync(ShopId);
        var deleted = await client.DeleteShopConnectionAsync(ShopId);

        Assert.Equal((HttpMethod.Post, "/v1/integrations/shops"), (handler.Requests[0].Method, handler.Requests[0].PathAndQuery));
        using var sent = JsonDocument.Parse(handler.Requests[0].Text!);
        Assert.Equal(("WooCommerce", "sms_optin"), (sent.RootElement.GetProperty("platform").GetString(), sent.RootElement.GetProperty("consentMetaKey").GetString()));
        Assert.Equal((ShopPlatform.WooCommerce, "lfs_5d0c9f3a", 12, 40), (created.Platform, created.Secret, created.Contacts, created.Orders));
        Assert.Equal("https://api.leiftur.is/v1/shops/019b2c40-0000-7000-8000-000000000002/events", created.Url);
        Assert.Single(all);
        Assert.Equal("acme.is", one!.Name);
        Assert.Null(missing);
        Assert.Equal((HttpMethod.Patch, $"/v1/integrations/shops/{ShopId}"), (handler.Requests[4].Method, handler.Requests[4].PathAndQuery));
        Assert.Equal($"/v1/integrations/shops/{ShopId}/orders?page=1&pageSize=100", handler.Requests[5].PathAndQuery);
        Assert.Equal((HttpMethod.Delete, true), (handler.Requests[6].Method, deleted));
    }

    [Fact]
    public async Task Connecting_a_shop_and_adding_an_automation_are_never_retried()
    {
        var (shops, shopHandler) = Create(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<LeifturApiException>(() => shops.CreateShopConnectionAsync(new CreateShopConnectionRequest { Platform = ShopPlatform.Custom, Name = "acme.is" }));
        Assert.Single(shopHandler.Requests);

        var (automations, automationHandler) = Create(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<LeifturApiException>(() => automations.CreateShopAutomationAsync(ShopId, new SaveShopAutomationRequest { Name = "Welcome", Trigger = ShopTrigger.Subscribed, From = "Acme", Body = "Velkomin" }));
        Assert.Single(automationHandler.Requests);
    }

    [Fact]
    public async Task Automations_are_added_listed_changed_and_removed()
    {
        const string automation = """
            { "id": "019b2c41-0000-7000-8000-000000000003", "name": "Reward", "trigger": "SpentOver", "threshold": 10000, "from": "Acme",
              "body": "Þú átt inneign, {{first_name|vinur}}!", "templateId": null, "isActive": true, "sent": 7,
              "lastSentAt": "2026-12-01T12:00:00+00:00", "lastError": null, "createdAt": "2026-11-30T10:00:00+00:00" }
            """;
        var (client, handler) = Create(n => n switch
        {
            1 => Json(HttpStatusCode.Created, automation),
            2 => Json(HttpStatusCode.OK, "[" + automation + "]"),
            3 => Json(HttpStatusCode.OK, automation),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var request = new SaveShopAutomationRequest { Name = "Reward", Trigger = ShopTrigger.SpentOver, Threshold = 10_000m, From = "Acme", Body = "Þú átt inneign, {{first_name|vinur}}!" };

        var created = await client.CreateShopAutomationAsync(ShopId, request);
        var all = await client.ListShopAutomationsAsync(ShopId);
        await client.UpdateShopAutomationAsync(ShopId, AutomationId, request with { IsActive = false });
        var deleted = await client.DeleteShopAutomationAsync(ShopId, AutomationId);

        using var sent = JsonDocument.Parse(handler.Requests[0].Text!);
        Assert.Equal(("SpentOver", 10_000m), (sent.RootElement.GetProperty("trigger").GetString(), sent.RootElement.GetProperty("threshold").GetDecimal()));
        Assert.Equal((ShopTrigger.SpentOver, 10_000m, 7), (created.Trigger, created.Threshold, created.Sent));
        Assert.Single(all);
        Assert.Equal((HttpMethod.Put, $"/v1/integrations/shops/{ShopId}/automations/{AutomationId}"), (handler.Requests[2].Method, handler.Requests[2].PathAndQuery));
        Assert.False(deleted);
    }

    [Fact]
    public async Task A_shop_without_webhooks_posts_its_own_signed_event_without_an_api_key()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var sender = new ShopEventSender(new HttpClient(handler));
        var url = new Uri("https://api.leiftur.is/v1/shops/019b2c40-0000-7000-8000-000000000002/events");

        await sender.SendAsync(url, "lfs_secret_secret_secret", new ShopEvent
        {
            Phone = "7801512", FirstName = "Anna", SmsConsent = true,
            Order = new ShopEventOrder("A-1001", 12_900m, "ISK", new DateTimeOffset(2026, 11, 30, 14, 5, 0, TimeSpan.Zero), "1001"),
        });

        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Post, url.PathAndQuery, null, "application/json"), (request.Method, request.PathAndQuery, request.Authorization, request.ContentType));
        // The signature is over the very bytes that were sent.
        Assert.Equal(Convert.ToBase64String(System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes("lfs_secret_secret_secret"), request.Body!)), request.Signature);

        using var sent = JsonDocument.Parse(request.Text!);
        var root = sent.RootElement;
        Assert.Equal(("7801512", "Anna", true), (root.GetProperty("phone").GetString(), root.GetProperty("firstName").GetString(), root.GetProperty("smsConsent").GetBoolean()));
        Assert.Equal(("A-1001", "1001", 12_900m, "ISK"), (root.GetProperty("order").GetProperty("id").GetString(), root.GetProperty("order").GetProperty("number").GetString(),
            root.GetProperty("order").GetProperty("total").GetDecimal(), root.GetProperty("order").GetProperty("currency").GetString()));
        // What was not said is left out, so "no word on consent" is not read as a no.
        Assert.False(root.TryGetProperty("lastName", out _));
        Assert.False(root.TryGetProperty("consentAt", out _));
    }

    [Fact]
    public async Task A_refused_shop_event_says_why()
    {
        var sender = new ShopEventSender(new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))));

        var refused = await Assert.ThrowsAsync<LeifturApiException>(() => sender.SendAsync(new Uri("https://api.leiftur.is/v1/shops/x/events"), "wrong-secret-wrong", new ShopEvent { Phone = "7801512" }));

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Contains("signing secret", refused.Message);
    }

    [Fact]
    public void The_shop_event_sender_registers_with_dependency_injection()
    {
        var services = new ServiceCollection();
        services.AddLeifturShopEvents();
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<ShopEventSender>());
    }
}

public class NewWebhookEventsTests
{
    [Fact]
    public void A_finished_send_is_read_with_its_counts()
    {
        var payload = LeifturWebhook.Parse("""
            { "events": [ { "id": "019a9d52-1c3e-7d11-9f20-4a5b6c7d8e9f", "type": "batch.completed", "createdAt": "2026-12-01T14:21:07+00:00",
              "message": null, "url": null, "number": null, "listId": null, "shop": null, "automation": null, "error": null,
              "batch": { "id": "019a9d2e-6f3b-7c41-9a55-0d1f6c2b8e10", "reference": "sale-november", "contactListId": "019a9e11-0000-7000-8000-000000000001",
                         "totalMessages": 1200, "counts": { "Sent": 1188, "Failed": 12 },
                         "createdAt": "2026-12-01T14:00:00+00:00", "completedAt": "2026-12-01T14:21:03+00:00" } } ] }
            """);

        var e = Assert.Single(payload.Events);
        Assert.Equal(WebhookEventTypes.BatchCompleted, e.Type);
        Assert.Null(e.Message);
        var batch = e.Batch!;
        Assert.Equal(("sale-november", 1200, 1188, 12), (batch.Reference, batch.TotalMessages, batch.Counts[MessageStatus.Sent], batch.Counts[MessageStatus.Failed]));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 14, 21, 3, TimeSpan.Zero), batch.CompletedAt);
        Assert.Equal(Guid.Parse("019a9e11-0000-7000-8000-000000000001"), batch.ContactListId);
    }

    [Fact]
    public void A_failing_shop_and_a_failed_automation_are_read_with_what_went_wrong()
    {
        var payload = LeifturWebhook.Parse("""
            { "events": [
              { "id": "019a9d52-0000-7000-8000-000000000001", "type": "shop.failing", "createdAt": "2026-12-01T14:00:00+00:00",
                "shop": { "id": "019b2c40-0000-7000-8000-000000000002", "name": "acme.is", "platform": "WooCommerce" },
                "error": "An event was turned away because its signature did not match the signing secret." },
              { "id": "019a9d52-0000-7000-8000-000000000002", "type": "automation.failed", "createdAt": "2026-12-01T14:05:00+00:00",
                "shop": { "id": "019b2c40-0000-7000-8000-000000000002", "name": "acme.is", "platform": "Custom" },
                "automation": { "id": "019b2c41-0000-7000-8000-000000000003", "name": "Welcome", "trigger": "Subscribed" },
                "number": "3547801512", "error": "No value for {{nickname}} for +3547801512." } ] }
            """);

        var shop = payload.Events[0];
        Assert.Equal(WebhookEventTypes.ShopFailing, shop.Type);
        Assert.Equal(new WebhookShop(Guid.Parse("019b2c40-0000-7000-8000-000000000002"), "acme.is", ShopPlatform.WooCommerce), shop.Shop);
        Assert.Contains("signature", shop.Error);
        Assert.Null(shop.Automation);

        var automation = payload.Events[1];
        Assert.Equal(WebhookEventTypes.AutomationFailed, automation.Type);
        Assert.Equal(new WebhookAutomation(Guid.Parse("019b2c41-0000-7000-8000-000000000003"), "Welcome", ShopTrigger.Subscribed), automation.Automation);
        Assert.Equal((ShopPlatform.Custom, "3547801512"), (automation.Shop!.Platform, automation.Number));
        Assert.Contains("{{nickname}}", automation.Error);
    }

    [Fact]
    public void Clicks_and_contact_events_are_read_with_their_address_number_and_list()
    {
        var payload = LeifturWebhook.Parse("""
            { "events": [
              { "id": "019a9d52-0000-7000-8000-000000000003", "type": "message.clicked", "createdAt": "2026-12-01T14:00:00+00:00", "url": "https://acme.is/sale" },
              { "id": "019a9d52-0000-7000-8000-000000000004", "type": "contact.unsubscribed", "createdAt": "2026-12-01T14:01:00+00:00", "number": "3547801512", "listId": null },
              { "id": "019a9d52-0000-7000-8000-000000000005", "type": "contact.subscribed", "createdAt": "2026-12-01T14:02:00+00:00", "number": "3547801513",
                "listId": "019a9e11-0000-7000-8000-000000000001" } ] }
            """);

        Assert.Equal((WebhookEventTypes.MessageClicked, "https://acme.is/sale"), (payload.Events[0].Type, payload.Events[0].Url));
        // No list means the unsubscribe put the number on the suppression list instead.
        Assert.Equal((WebhookEventTypes.ContactUnsubscribed, "3547801512", null), (payload.Events[1].Type, payload.Events[1].Number, payload.Events[1].ListId));
        Assert.Equal((WebhookEventTypes.ContactSubscribed, Guid.Parse("019a9e11-0000-7000-8000-000000000001")), (payload.Events[2].Type, payload.Events[2].ListId!.Value));
    }

    [Fact]
    public void An_event_of_a_kind_this_version_does_not_know_is_still_read()
    {
        var payload = LeifturWebhook.Parse("""
            { "events": [ { "id": "019a9d52-0000-7000-8000-000000000006", "type": "something.new", "createdAt": "2026-12-01T14:00:00+00:00", "somethingElse": { "a": 1 } } ] }
            """);

        var e = Assert.Single(payload.Events);
        Assert.Equal("something.new", e.Type);
        Assert.Null(e.Batch);
    }
}

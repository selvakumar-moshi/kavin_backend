using System.Net.Http.Headers;
using System.Text.Json;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    // Picks the service for each device: an iPhone registers an Expo push token, an Android phone an FCM token
    public class PushSender : IPushSender
    {
        private readonly FcmPushSender _fcm;
        private readonly ExpoPushSender _expo;

        public PushSender(FcmPushSender fcm, ExpoPushSender expo)
        {
            _fcm = fcm;
            _expo = expo;
        }

        public async Task<PushSendResult> SendAsync(IReadOnlyList<string> tokens, PushMessage message, CancellationToken cancellationToken = default)
        {
            // Every push goes through here: what the admin wrote in the editor is HTML, which a phone would show as it is
            message = message with { Title = PlainText.From(message.Title), Body = PlainText.From(message.Body) };
            var expoTokens = tokens.Where(ExpoPushSender.IsExpoToken).ToList();
            if (expoTokens.Count == 0)
            {
                return await _fcm.SendAsync(tokens, message, cancellationToken);
            }

            var expo = await _expo.SendAsync(expoTokens, message, cancellationToken);
            var fcmTokens = tokens.Where(t => !ExpoPushSender.IsExpoToken(t)).ToList();
            if (fcmTokens.Count == 0)
            {
                return expo;
            }

            PushSendResult fcm;
            try
            {
                fcm = await _fcm.SendAsync(fcmTokens, message, cancellationToken);
            }
            catch (InvalidOperationException ex)
            {
                // Firebase isn't configured: the iPhones already got theirs, so report it instead of losing that result
                fcm = new PushSendResult(0, fcmTokens.Count, new List<string>(), ex.Message);
            }
            return new PushSendResult(expo.Success + fcm.Success, expo.Failure + fcm.Failure,
                expo.InvalidTokens.Concat(fcm.InvalidTokens).ToList(), expo.Error ?? fcm.Error);
        }
    }

    // Sends to iPhones through Expo's push service (a third party: it receives the token, title, text and data of each push, and
    // hands them to Apple). See https://docs.expo.dev/push-notifications/sending-notifications/
    // Optional: Expo:AccessToken, needed only when "enhanced push security" is switched on in the Expo account.
    public class ExpoPushSender : IPushSender
    {
        public const string ClientName = "expo-push";
        private const string BaseUrl = "https://exp.host/--/api/v2/push/";
        private const int BatchSize = 100; // Expo's limit per request
        private static readonly TimeSpan ReceiptDelay = TimeSpan.FromMinutes(15); // when Expo says receipts are ready
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ExpoPushSender> _logger;

        public ExpoPushSender(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<ExpoPushSender> logger)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _logger = logger;
        }

        public static bool IsExpoToken(string token)
            => (token.StartsWith("ExponentPushToken[", StringComparison.Ordinal) || token.StartsWith("ExpoPushToken[", StringComparison.Ordinal)) && token.EndsWith(']');

        private sealed record Reply<T>(T? Data, List<Problem>? Errors);
        private sealed record Problem(string? Code, string? Message);
        // A ticket (answer to a send) and a receipt (how Apple answered) look the same
        private sealed record Ticket(string? Status, string? Id, string? Message, TicketDetails? Details);
        private sealed record TicketDetails(string? Error);

        public async Task<PushSendResult> SendAsync(IReadOnlyList<string> tokens, PushMessage message, CancellationToken cancellationToken = default)
        {
            int success = 0, failure = 0;
            var invalid = new List<string>();
            var receiptIds = new List<string>();
            string? error = null;

            foreach (var batch in tokens.Chunk(BatchSize))
            {
                try
                {
                    var body = batch.Select(token => new { to = token, title = message.Title, body = message.Body, data = message.Data, sound = "default", priority = "high" });
                    var tickets = await PostAsync<List<Ticket>>("send", body, cancellationToken) ?? new();
                    for (var i = 0; i < batch.Length; i++)
                    {
                        var ticket = i < tickets.Count ? tickets[i] : null;
                        if (ticket?.Status == "ok")
                        {
                            success++;
                            if (ticket.Id != null) receiptIds.Add(ticket.Id);
                            continue;
                        }
                        failure++;
                        if (ticket?.Details?.Error == "DeviceNotRegistered")
                        {
                            invalid.Add(batch[i]);
                        }
                        else
                        {
                            error ??= ticket?.Message ?? "Expo did not confirm the push";
                        }
                    }
                }
                // A timeout is also an OperationCanceledException; only a real cancellation is passed on
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Expo push batch of {Count} tokens failed", batch.Length);
                    failure += batch.Length;
                    error ??= ex.Message;
                }
            }

            if (receiptIds.Count > 0)
            {
                _ = LogReceiptErrorsAsync(receiptIds);
            }
            return new PushSendResult(success, failure, invalid, error);
        }

        // "ok" above only means Expo took the push. Whether Apple accepted it (e.g. a missing or expired APNs key) is known later, so
        // it is looked up then and written to the log. A dead token is removed by the next send, which reports it in its ticket.
        private async Task LogReceiptErrorsAsync(List<string> ids)
        {
            try
            {
                await Task.Delay(ReceiptDelay);
                foreach (var batch in ids.Chunk(1000))
                {
                    var receipts = await PostAsync<Dictionary<string, Ticket>>("getReceipts", new { ids = batch }, CancellationToken.None) ?? new();
                    foreach (var problem in receipts.Values.Where(r => r.Status == "error").GroupBy(r => (r.Details?.Error, r.Message)))
                    {
                        _logger.LogWarning("Expo could not deliver {Count} push(es): {Error} {Message}", problem.Count(), problem.Key.Error, problem.Key.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Expo push receipts could not be checked");
            }
        }

        private async Task<T?> PostAsync<T>(string path, object body, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path) { Content = JsonContent.Create(body, options: Json) };
            var accessToken = _configuration["Expo:AccessToken"];
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }
            using var response = await _httpClientFactory.CreateClient(ClientName).SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            Reply<T>? reply = null;
            try
            {
                reply = JsonSerializer.Deserialize<Reply<T>>(text, Json);
            }
            catch (JsonException) when (!response.IsSuccessStatusCode)
            {
                // Not JSON (e.g. a proxy's error page): the status below says enough
            }
            if (!response.IsSuccessStatusCode || reply?.Errors?.Count > 0)
            {
                throw new HttpRequestException($"Expo push service: {reply?.Errors?.FirstOrDefault()?.Message ?? $"HTTP {(int)response.StatusCode}"}");
            }
            return reply == null ? default : reply.Data;
        }
    }
}

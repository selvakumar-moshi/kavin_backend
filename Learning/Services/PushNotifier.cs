using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    // Sends a one-off push to some students' devices (payment status, new course / batch). Unlike a Notification record it is
    // not stored or listed in the app - it only reaches the phone.
    public interface IPushNotifier
    {
        /// <summary>userIds null = every registered device. Never throws: a push that can't be sent must not fail the action that triggered it.</summary>
        /// <returns>Status: Sent, PartiallyFailed or Failed (see Constants.PushStatuses), and a short reason when it isn't Sent.</returns>
        Task<(string Status, string? Message)> SendAsync(IEnumerable<string>? userIds, string title, string body, Dictionary<string, string>? data = null);
    }

    public class PushNotifier : IPushNotifier
    {
        private readonly IDeviceTokenRepository _deviceTokenRepository;
        private readonly IPushSender _pushSender;
        private readonly ILogger<PushNotifier> _logger;

        public PushNotifier(IDeviceTokenRepository deviceTokenRepository, IPushSender pushSender, ILogger<PushNotifier> logger)
        {
            _deviceTokenRepository = deviceTokenRepository;
            _pushSender = pushSender;
            _logger = logger;
        }

        public async Task<(string Status, string? Message)> SendAsync(IEnumerable<string>? userIds, string title, string body, Dictionary<string, string>? data = null)
        {
            try
            {
                var ids = userIds?.Distinct().ToList();
                if (ids is { Count: 0 })
                {
                    return (Constants.PushStatuses.Failed, "No recipients");
                }

                var tokens = (await _deviceTokenRepository.GetTokensAsync(ids)).Distinct().ToList();
                if (tokens.Count == 0)
                {
                    return (Constants.PushStatuses.Failed, "The student has no registered device");
                }

                // Every system push says what it is, so the app doesn't file it under a default type (e.g. Flash)
                var payload = new Dictionary<string, string>(data ?? new Dictionary<string, string>())
                {
                    ["notificationType"] = Constants.NotificationTypes.System
                };
                var result = await _pushSender.SendAsync(tokens, new PushMessage(title, body, null, payload));
                if (result.InvalidTokens.Count > 0)
                {
                    await _deviceTokenRepository.RemoveTokensAsync(result.InvalidTokens);
                }
                if (result.Failure > 0)
                {
                    _logger.LogWarning("Push \"{Title}\": {Success} sent, {Failure} failed ({Error})", title, result.Success, result.Failure, result.Error);
                }

                return result.Failure == 0 ? (Constants.PushStatuses.Sent, null)
                    : result.Success == 0 ? (Constants.PushStatuses.Failed, result.Error ?? "The push could not be delivered")
                    : (Constants.PushStatuses.PartiallyFailed, result.Error);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Push \"{Title}\" could not be sent", title);
                return (Constants.PushStatuses.Failed, ex.Message);
            }
        }
    }
}

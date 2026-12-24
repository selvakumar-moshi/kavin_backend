namespace LearningBackendAPI.DTOs
{
    public class DeviceTokenRequest
    {
        // From the mobile app: the FCM registration token (Android) or the Expo push token, "ExponentPushToken[...]" (iPhone)
        public string Token { get; set; } = "";
        // Optional: "android" or "ios"
        public string? Platform { get; set; }
    }
}

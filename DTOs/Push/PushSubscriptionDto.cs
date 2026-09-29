namespace Marketplace.API.DTOs.Push;

public class PushSubscriptionDto
{
    public string Endpoint { get; set; } = null!;

    public string P256dh { get; set; } = null!;

    public string Auth { get; set; } = null!;
}

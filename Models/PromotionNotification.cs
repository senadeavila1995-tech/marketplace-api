namespace Marketplace.API.Models;

public class PromotionNotification
{
    public int Id { get; set; }

    public int PromotionId { get; set; }

    public int UserId { get; set; }

    public DateTime SentAt { get; set; }

    public Promotion Promotion { get; set; } = null!;
}

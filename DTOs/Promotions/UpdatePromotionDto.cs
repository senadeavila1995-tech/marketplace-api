namespace Marketplace.API.DTOs.Promotions;

public class UpdatePromotionDto
{
    public int ProductId { get; set; }

    public string Title { get; set; } = null!;

    public string? Description { get; set; }

    public DateTime StartsAt { get; set; }

    public DateTime EndsAt { get; set; }

    public bool IsActive { get; set; }

    public bool IsFeatured { get; set; }
}

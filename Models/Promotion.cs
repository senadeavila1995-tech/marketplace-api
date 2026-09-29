using System;

namespace Marketplace.API.Models;

public class Promotion
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    public string Title { get; set; } = null!;

    public string? Description { get; set; }

    public DateTime StartsAt { get; set; }

    public DateTime EndsAt { get; set; }

    public bool IsActive { get; set; }

    public bool IsFeatured { get; set; }

    public DateTime CreatedAt { get; set; }

    public Product Product { get; set; } = null!;
}

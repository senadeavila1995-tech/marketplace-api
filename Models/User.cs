namespace Marketplace.API.Models;

public class User
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public string Role { get; set; } = "CUSTOMER";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Google OAuth
    public string? GoogleId { get; set; }

    public string AuthProvider { get; set; } = "LOCAL";

    // Consentimiento de publicidad
    public bool PromotionsAuthorized { get; set; } = false;

    public DateTime? PromotionsAuthorizedAt { get; set; }

    // Aceptación de términos y condiciones
    public bool TermsAccepted { get; set; } = false;

    public DateTime? TermsAcceptedAt { get; set; }
}

namespace Marketplace.API.DTOs.Auth;

public class GoogleLoginDto
{
    public string Credential { get; set; } = string.Empty;

    public bool TermsAccepted { get; set; }

    public bool PromotionsAuthorized { get; set; }
}

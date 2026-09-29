using Google.Apis.Auth;
using Marketplace.API.Data;
using Marketplace.API.Models;
using Marketplace.API.DTOs.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Marketplace.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IConfiguration _config;

    public AuthController(AppDbContext context, IConfiguration config)
    {
        _context = context;
        _config = config;
    }

    // REGISTER
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterDto dto)
    {
        var exists = await _context.Users.AnyAsync(x => x.Email == dto.Email);

        if (exists)
            return BadRequest("Email ya registrado");

        if (!dto.PromotionsAuthorized)
            return BadRequest(
                "Debes aceptar el acuerdo de comunicaciones y promociones para crear la cuenta."
            );

        var role = dto.Role?.ToUpper();

        var allowedRoles = new[] { "CUSTOMER", "SELLER" };

        if (string.IsNullOrWhiteSpace(role) || !allowedRoles.Contains(role))
            return BadRequest("Rol inválido. Solo CUSTOMER o SELLER");

        var user = new User
        {
            Name = dto.Name,
            Email = dto.Email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
            Role = role,
            CreatedAt = DateTime.UtcNow,
            PromotionsAuthorized = dto.PromotionsAuthorized,
            PromotionsAuthorizedAt = dto.PromotionsAuthorized
                ? DateTime.UtcNow
                : null
        };

        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        return Ok(new
        {
            user.Id,
            user.Name,
            user.Email,
            user.Role
        });
    }

    // LOGIN TRADICIONAL
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(x => x.Email == dto.Email);

        if (user == null)
            return Unauthorized("Usuario no encontrado");

        if (user.AuthProvider == "GOOGLE")
            return BadRequest(
                "Esta cuenta fue creada con Google. Inicia sesión con Google."
            );

        var valid = BCrypt.Net.BCrypt.Verify(
            dto.Password,
            user.PasswordHash
        );

        if (!valid)
            return Unauthorized("Password incorrecto");

        var token = GenerateToken(user);

        var store = await _context.Stores
            .FirstOrDefaultAsync(s => s.UserId == user.Id);

        return Ok(new
        {
            token,
            user = new
            {
                user.Id,
                user.Name,
                user.Email,
                user.Role,
                storeId = store?.Id
            }
        });
    }

    // GOOGLE LOGIN / REGISTER
    [HttpPost("google")]
    public async Task<IActionResult> GoogleLogin(GoogleLoginDto dto)
    {
        Console.WriteLine(
            $"[GOOGLE LOGIN] TermsAccepted={dto.TermsAccepted} PromotionsAuthorized={dto.PromotionsAuthorized}"
        );

        if (string.IsNullOrWhiteSpace(dto.Credential))
            return BadRequest("Credencial de Google requerida.");

        var clientId = _config["Google:ClientId"];

        if (string.IsNullOrWhiteSpace(clientId) ||
            clientId == "PENDIENTE_GOOGLE_CLIENT_ID" ||
            clientId == "TU_CLIENT_ID")
        {
            return StatusCode(
                500,
                "Google ClientId no está configurado correctamente."
            );
        }

        GoogleJsonWebSignature.Payload payload;

        try
        {
            payload = await GoogleJsonWebSignature.ValidateAsync(
                dto.Credential,
                new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = new[] { clientId }
                }
            );
        }
        catch
        {
            return Unauthorized("Credencial de Google inválida.");
        }

        if (!payload.EmailVerified)
            return Unauthorized("El correo de Google no está verificado.");

        // Buscar primero por GoogleId.
        var user = await _context.Users
            .FirstOrDefaultAsync(x => x.GoogleId == payload.Subject);

        // Usuario Google existente.
        if (user != null)
        {
            // La aceptación de términos es obligatoria.
            if (!user.TermsAccepted)
            {
                if (!dto.TermsAccepted)
                {
                    return Conflict(new
                    {
                        code = "TERMS_REQUIRED",
                        message = "Debes aceptar los Términos y condiciones para continuar."
                    });
                }

                user.TermsAccepted = true;
                user.TermsAcceptedAt = DateTime.UtcNow;
            }

            // La autorización promocional es independiente de los términos.
            // Solo se activa cuando el usuario la marca explícitamente.
            if (dto.PromotionsAuthorized && !user.PromotionsAuthorized)
            {
                user.PromotionsAuthorized = true;
                user.PromotionsAuthorizedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();

            var tokenExisting = GenerateToken(user);

            var storeExisting = await _context.Stores
                .FirstOrDefaultAsync(s => s.UserId == user.Id);

            return Ok(new
            {
                token = tokenExisting,
                user = new
                {
                    user.Id,
                    user.Name,
                    user.Email,
                    user.Role,
                    storeId = storeExisting?.Id
                }
            });
        }

        // No vincular automáticamente una cuenta LOCAL existente.
        var emailUser = await _context.Users
            .FirstOrDefaultAsync(x => x.Email == payload.Email);

        if (emailUser != null)
        {
            return Conflict(
                "Ya existe una cuenta con este correo. Inicia sesión con tu método actual."
            );
        }

        // Términos obligatorios para crear una nueva cuenta Google.
        if (!dto.TermsAccepted)
        {
            return Conflict(new
            {
                code = "TERMS_REQUIRED",
                message = "Debes aceptar los Términos y condiciones para crear tu cuenta."
            });
        }

        var newUser = new User
        {
            Name = string.IsNullOrWhiteSpace(payload.Name)
                ? payload.Email
                : payload.Name,

            Email = payload.Email,

            // Google es el método real de autenticación.
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(
                Guid.NewGuid().ToString()
            ),

            Role = "CUSTOMER",

            CreatedAt = DateTime.UtcNow,

            GoogleId = payload.Subject,

            AuthProvider = "GOOGLE",

            PromotionsAuthorized = dto.PromotionsAuthorized,

            PromotionsAuthorizedAt = dto.PromotionsAuthorized
                ? DateTime.UtcNow
                : null,

            TermsAccepted = true,

            TermsAcceptedAt = DateTime.UtcNow
        };

        _context.Users.Add(newUser);
        await _context.SaveChangesAsync();

        var token = GenerateToken(newUser);

        return Ok(new
        {
            token,
            user = new
            {
                newUser.Id,
                newUser.Name,
                newUser.Email,
                newUser.Role,
                storeId = (int?)null
            }
        });
    }

    // JWT
    private string GenerateToken(User user)
    {
        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(_config["Jwt:Key"]!)
        );

        var claims = new[]
        {
            new Claim(
                ClaimTypes.NameIdentifier,
                user.Id.ToString()
            ),

            new Claim(
                ClaimTypes.Email,
                user.Email
            ),

            new Claim(
                ClaimTypes.Role,
                user.Role
            )
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(5),
            signingCredentials: new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256
            )
        );

        return new JwtSecurityTokenHandler()
            .WriteToken(token);
    }
}

string? password = Environment.GetEnvironmentVariable("MARKETPLACE_ADMIN_PASSWORD");

if (string.IsNullOrWhiteSpace(password))
{
    Console.Error.WriteLine("No se recibió la contraseña.");
    return 1;
}

Console.WriteLine(BCrypt.Net.BCrypt.HashPassword(password));
return 0;

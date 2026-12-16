using Application.Repositories;
using Application.Services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Application.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Services;

public sealed class AuthService(
    ILoginRepository loginRepository,
    IUserRepository userRepository,
    IConfiguration configuration,
    ISidProtector sidProtector,
    IPasswordHasher<Login> passwordHasher) : IAuthService
{
    public async Task<(long LoginId, string Sid, bool MustChangePassword)?> LoginAsync(string loginValue, string password)
    {
        var login = await loginRepository.GetByLoginAsync(loginValue);
        if (login == null)
            return null;

        var verification = VerifyPassword(login, password);
        if (!verification.Verified) return null;
        if (verification.Rehash)
        {
            login.PasswordHash = passwordHasher.HashPassword(login, password);
            await loginRepository.SaveChangesAsync();
        }
        
        return (
            login.Id,
            sidProtector.Protect(CreateToken(login.Id, login.LoginValue, login.MustChangePassword)),
            login.MustChangePassword);
    }
    
    public async Task<List<(
        long EventId,
        string EventName,
        string RoleName,
        DateOnly EventDate,
        DateTimeOffset CreatedAt,
        string CreatedByName,
        long? LogoImageId,
        bool IsArchived)>> GetAvailableEventsAsync(long loginId)
    {
        var users = await userRepository.GetByLoginIdAsync(loginId);
        var result = new List<(long, string, string, DateOnly, DateTimeOffset, string, long?, bool)>();
        
        foreach (var user in users)
        {
            if (user.Event != null && user.Role != null)
            {
                var owner = user.Event.Owner;
                var createdByName = owner == null
                    ? "—"
                    : string.Join(" ", new[] { owner.Surname, owner.Name, owner.AdditionalName }
                        .Where(part => !string.IsNullOrWhiteSpace(part)));

                result.Add((
                    user.EventId,
                    user.Event.Name,
                    user.Role.Name,
                    user.Event.EventDate,
                    user.Event.CreatedAt,
                    createdByName,
                    user.Event.LogoImageId,
                    user.Event.IsArchived));
            }
        }
        
        return result;
    }
    
    public async Task<long?> RegisterUserAsync(string loginValue, string password)
    {
        var existingLogin = await loginRepository.GetByLoginAsync(loginValue);
        if (existingLogin != null)
            return null;
        
        var login = new Application.Entities.Login
        {
            Id = 0,
            LoginValue = loginValue,
            PasswordHash = string.Empty,
            MustChangePassword = false,
            CreatedAt = DateTimeOffset.UtcNow
        };
        login.PasswordHash = passwordHasher.HashPassword(login, password);
        
        await loginRepository.AddAsync(login);
        await loginRepository.SaveChangesAsync();
        
        return login.Id;
    }

    public async Task<Application.Entities.Login> CreatePendingLoginAsync(string loginValue, string accountEmail)
    {
        var login = new Application.Entities.Login
        {
            Id = 0,
            LoginValue = loginValue,
            PasswordHash = string.Empty,
            AccountEmail = accountEmail.Trim(),
            MustChangePassword = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        var unavailablePassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        login.PasswordHash = passwordHasher.HashPassword(login, unavailablePassword);

        await loginRepository.AddAsync(login);
        await loginRepository.SaveChangesAsync();
        return login;
    }

    public async Task InvalidatePasswordAsync(long loginId)
    {
        var login = await loginRepository.GetByIdAsync(loginId)
            ?? throw new InvalidOperationException($"Login {loginId} not found");

        login.PasswordHash = passwordHasher.HashPassword(login, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        login.MustChangePassword = true;
        await loginRepository.SaveChangesAsync();
    }

    public async Task<string?> ChangePasswordAsync(
        long loginId,
        string currentPassword,
        string newPassword)
    {
        var login = await loginRepository.GetByIdAsync(loginId);
        if (login == null || !VerifyPassword(login, currentPassword).Verified)
            return null;

        login.PasswordHash = passwordHasher.HashPassword(login, newPassword);
        login.MustChangePassword = false;
        await loginRepository.SaveChangesAsync();

        return sidProtector.Protect(CreateToken(login.Id, login.LoginValue, false));
    }
    
    private string CreateToken(long loginId, string login, bool mustChangePassword)
    {
        var jwtKey = configuration["Jwt:Key"]!;
        var jwtIssuer = configuration["Jwt:Issuer"]!;
        var jwtAudience = configuration["Jwt:Audience"]!;
        
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        
        var claims = new List<System.Security.Claims.Claim>
        {
            new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, loginId.ToString()),
            new System.Security.Claims.Claim("login", login),
            new System.Security.Claims.Claim("must_change_password", mustChangePassword.ToString().ToLowerInvariant())
        };
        
        var token = new JwtSecurityToken(
            issuer: jwtIssuer,
            audience: jwtAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(24),
            signingCredentials: creds);
        
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
    
    private (bool Verified, bool Rehash) VerifyPassword(Login login, string password)
    {
        if (IsLegacyHash(login.PasswordHash))
        {
            var expected = Convert.FromBase64String(login.PasswordHash);
            var actual = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            return (CryptographicOperations.FixedTimeEquals(expected, actual), true);
        }

        var result = passwordHasher.VerifyHashedPassword(login, login.PasswordHash, password);
        return (result != PasswordVerificationResult.Failed, result == PasswordVerificationResult.SuccessRehashNeeded);
    }

    private static bool IsLegacyHash(string hash)
        => hash.Length == 44 && Convert.TryFromBase64String(hash, new Span<byte>(new byte[32]), out var written) && written == 32;
}

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace SnapPick.API.Auth;

public class JwtOptions
{
    public string Issuer { get; set; } = "SnapPick";
    public string Audience { get; set; } = "SnapPick";
    public string Key { get; set; } = "";
    public int ExpiryHours { get; set; } = 8;
}

public class TokenService(JwtOptions options)
{
    public string Create(int id, string role, string name, string email)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, id.ToString()),
            new Claim(ClaimTypes.Role, role),
            new Claim(ClaimTypes.Name, name),
            new Claim(ClaimTypes.Email, email)
        };
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(options.Issuer, options.Audience, claims,
            expires: DateTime.UtcNow.AddHours(options.ExpiryHours), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

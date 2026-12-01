using System.Security.Cryptography;
using System.Text;

namespace WorkoutAgentic.Api.Features.Auth;

public sealed class StudentInvitation
{
    public string TokenHash { get; set; } = "";
    public string NormalizedEmail { get; set; } = "";
    public DateTime ExpiresUtc { get; set; }
    public DateTime? ConsumedUtc { get; set; }
    public int AccessDays { get; set; }

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

using HrAssistant.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using IAppPasswordHasher = HrAssistant.Application.Common.Interfaces.IPasswordHasher;

namespace HrAssistant.Infrastructure.Identity;

/// <summary>Wraps ASP.NET Identity's PBKDF2 hasher (salted, 100k iterations, versioned format).</summary>
public class PasswordHasher : IAppPasswordHasher
{
    private static readonly PasswordHasher<User> Inner = new();
    private static readonly User Dummy = new();

    public string Hash(string password) => Inner.HashPassword(Dummy, password);

    public bool Verify(string hash, string password) =>
        Inner.VerifyHashedPassword(Dummy, hash, password) is PasswordVerificationResult.Success
            or PasswordVerificationResult.SuccessRehashNeeded;
}

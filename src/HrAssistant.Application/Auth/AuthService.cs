using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Common.Validation;
using HrAssistant.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HrAssistant.Application.Auth;

/// <summary>401 — bad credentials or inactive account. Mapped by the API middleware.</summary>
public class AuthenticationFailedException : Exception
{
    public AuthenticationFailedException() : base("Invalid e-mail or password.") { }
}

public class AuthService
{
    private readonly IAppDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IJwtTokenService _tokens;
    private readonly ICurrentUser _currentUser;

    public AuthService(IAppDbContext db, IPasswordHasher hasher, IJwtTokenService tokens, ICurrentUser currentUser)
    {
        _db = db;
        _hasher = hasher;
        _tokens = tokens;
        _currentUser = currentUser;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        new Validator()
            .RequireEmail("email", request.Email)
            .RequireNotEmpty("password", request.Password)
            .ThrowIfInvalid();

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users
            .Include(u => u.Employee)
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        // Same error for unknown e-mail, wrong password and deactivated account: no user enumeration.
        if (user is null || !user.IsActive || !_hasher.Verify(user.PasswordHash, request.Password))
            throw new AuthenticationFailedException();

        var (token, expiresAt) = _tokens.CreateToken(user);
        return new LoginResponse(token, expiresAt, UserDto.FromEntity(user));
    }

    public async Task<UserDto> GetMeAsync(CancellationToken ct = default)
    {
        var user = await _db.Users
            .Include(u => u.Employee)
            .FirstOrDefaultAsync(u => u.Id == _currentUser.UserId, ct)
            ?? throw new NotFoundException("User", _currentUser.UserId);

        return UserDto.FromEntity(user);
    }
}

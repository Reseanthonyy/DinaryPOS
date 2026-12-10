using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Users;

/// <summary>
/// Application operator or administrator account for authentication and operational traceability.
/// </summary>
public sealed class User : AuditableEntity
{
    private User()
    {
    }

    public string FullName { get; private set; } = string.Empty;

    public string Username { get; private set; } = string.Empty;

    public string NormalizedUsername { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public UserRole Role { get; private set; } = UserRole.Cashier;

    public DateTimeOffset? LastLoginAtUtc { get; private set; }

    public static string NormalizeUsername(string? username)
        => username?.Trim().ToUpperInvariant() ?? string.Empty;

    public static Result<string> ValidateFullName(string? fullName)
    {
        var clean = fullName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(clean))
        {
            return Result.Failure<string>(
                DomainError.Validation("User.EmptyFullName", "El nombre completo es obligatorio."));
        }

        if (clean.Length > 120)
        {
            return Result.Failure<string>(
                DomainError.Validation("User.FullNameTooLong", "El nombre completo no puede exceder 120 caracteres."));
        }

        return Result.Success(clean);
    }

    public static Result<string> ValidateUsername(string? username)
    {
        var clean = username?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(clean))
        {
            return Result.Failure<string>(
                DomainError.Validation("User.EmptyUsername", "El nombre de usuario es obligatorio."));
        }

        if (clean.Length < 2 || clean.Length > 40)
        {
            return Result.Failure<string>(
                DomainError.Validation("User.UsernameLength", "El usuario debe tener entre 2 y 40 caracteres."));
        }

        foreach (var c in clean)
        {
            if (char.IsWhiteSpace(c) || (!char.IsLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            {
                return Result.Failure<string>(
                    DomainError.Validation(
                        "User.InvalidUsernameChars",
                        "El usuario solo puede usar letras, números, punto (.), guion (-) o guion bajo (_), sin espacios."));
            }
        }

        return Result.Success(clean);
    }

    public static Result<string?> ValidateEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return Result.Success<string?>(null);
        }

        var clean = email.Trim();
        if (clean.Length > 150)
        {
            return Result.Failure<string?>(
                DomainError.Validation("User.EmailTooLong", "El correo electrónico no puede exceder 150 caracteres."));
        }

        var atIndex = clean.IndexOf('@');
        if (clean.Any(char.IsWhiteSpace) ||
            atIndex <= 0 ||
            atIndex != clean.LastIndexOf('@') ||
            atIndex >= clean.Length - 1)
        {
            return Result.Failure<string?>(
                DomainError.Validation("User.InvalidEmail", "El correo electrónico no tiene un formato válido."));
        }

        var domain = clean[(atIndex + 1)..];
        var dotIndex = domain.IndexOf('.');
        if (dotIndex <= 0 || dotIndex >= domain.Length - 1)
        {
            return Result.Failure<string?>(
                DomainError.Validation("User.InvalidEmail", "El correo electrónico no tiene un formato válido."));
        }

        return Result.Success<string?>(clean);
    }

    public static Result<string> ValidatePlainPassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return Result.Failure<string>(
                DomainError.Validation("User.EmptyPassword", "La contraseña es obligatoria."));
        }

        if (password.Length < 4 || password.Length > 128)
        {
            return Result.Failure<string>(
                DomainError.Validation("User.PasswordLength", "La contraseña debe tener entre 4 y 128 caracteres."));
        }

        return Result.Success(password);
    }

    public static Result<User> Create(
        string fullName,
        string username,
        string passwordHash,
        UserRole role,
        string? email,
        DateTimeOffset utcNow,
        Guid? explicitId = null)
    {
        var nameCheck = ValidateFullName(fullName);
        if (nameCheck.IsFailure)
        {
            return Result.Failure<User>(nameCheck.Error);
        }

        var usernameCheck = ValidateUsername(username);
        if (usernameCheck.IsFailure)
        {
            return Result.Failure<User>(usernameCheck.Error);
        }

        var emailCheck = ValidateEmail(email);
        if (emailCheck.IsFailure)
        {
            return Result.Failure<User>(emailCheck.Error);
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            return Result.Failure<User>(
                DomainError.Validation("User.EmptyPasswordHash", "La contraseña es obligatoria."));
        }

        if (!Enum.IsDefined(role))
        {
            return Result.Failure<User>(
                DomainError.Validation("User.InvalidRole", "El rol seleccionado no es válido."));
        }

        var user = new User
        {
            Id = explicitId ?? Guid.CreateVersion7(),
            FullName = nameCheck.Value,
            Username = usernameCheck.Value,
            NormalizedUsername = NormalizeUsername(usernameCheck.Value),
            Email = emailCheck.Value,
            PasswordHash = passwordHash.Trim(),
            Role = role,
            IsActive = true,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(user);
    }

    public Result UpdateProfile(
        string fullName,
        string username,
        UserRole role,
        string? email,
        DateTimeOffset utcNow)
    {
        var nameCheck = ValidateFullName(fullName);
        if (nameCheck.IsFailure)
        {
            return Result.Failure(nameCheck.Error);
        }

        var usernameCheck = ValidateUsername(username);
        if (usernameCheck.IsFailure)
        {
            return Result.Failure(usernameCheck.Error);
        }

        var emailCheck = ValidateEmail(email);
        if (emailCheck.IsFailure)
        {
            return Result.Failure(emailCheck.Error);
        }

        if (!Enum.IsDefined(role))
        {
            return Result.Failure(
                DomainError.Validation("User.InvalidRole", "El rol seleccionado no es válido."));
        }

        FullName = nameCheck.Value;
        Username = usernameCheck.Value;
        NormalizedUsername = NormalizeUsername(usernameCheck.Value);
        Role = role;
        Email = emailCheck.Value;
        MarkUpdated(utcNow);
        return Result.Success();
    }

    public Result ChangePasswordHash(string newPasswordHash, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
        {
            return Result.Failure(
                DomainError.Validation("User.EmptyPasswordHash", "La contraseña es obligatoria."));
        }

        PasswordHash = newPasswordHash.Trim();
        MarkUpdated(utcNow);
        return Result.Success();
    }

    public Result SetActive(bool isActive, DateTimeOffset utcNow)
    {
        if (isActive)
        {
            Activate(utcNow);
        }
        else
        {
            Deactivate(utcNow);
        }

        return Result.Success();
    }

    public void RecordLogin(DateTimeOffset utcNow)
    {
        LastLoginAtUtc = utcNow;
    }
}

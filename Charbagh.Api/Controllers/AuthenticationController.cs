using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Authentication.CreateUser;
using Charbagh.Application.Authentication.Login;
using Charbagh.Application.Authentication.Logout;
using Charbagh.Application.Authentication.RefreshToken;
using Charbagh.Application.Users.Create;
using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Infrastructure.Sms;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Charbagh.Api.Controllers.Identity;

[ApiController]
[Route("api/auth")]
public sealed class AuthenticationController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ICurrentUser _currentUser;
    private readonly CharbaghDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IRegistrationOtpService _otpService;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IRefreshTokenGenerator _refreshTokenGenerator;
    private readonly IConfiguration _configuration;

    public AuthenticationController(
        ISender sender,
        ICurrentUser currentUser,
        CharbaghDbContext context,
        IPasswordHasher passwordHasher,
        IRegistrationOtpService otpService,
        IJwtTokenGenerator jwtTokenGenerator,
        IRefreshTokenGenerator refreshTokenGenerator,
        IConfiguration configuration)
    {
        _sender = sender;
        _currentUser = currentUser;
        _context = context;
        _passwordHasher = passwordHasher;
        _otpService = otpService;
        _jwtTokenGenerator = jwtTokenGenerator;
        _refreshTokenGenerator = refreshTokenGenerator;
        _configuration = configuration;
    }

    [AllowAnonymous]
    [EnableRateLimiting("RegistrationOtp")]
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        [FromBody] RegisterMobileRequest request,
        CancellationToken cancellationToken)
    {
        var mobile = NormalizeMobile(request.Mobile);
        if (!IsValidMobile(mobile))
            return BadRequest(new { message = "شماره موبایل معتبر نیست." });

        var sendResult = await _otpService.SendAsync(mobile, cancellationToken);
        if (sendResult == OtpSendResult.CooldownActive)
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { code = "OTP_COOLDOWN", message = "برای ارسال مجدد کد، لطفاً ۶۰ ثانیه صبر کنید.", retryAfterSeconds = 60 });

        if (sendResult == OtpSendResult.SmsUnavailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "در حال حاضر امکان ارسال پیامک وجود ندارد. تنظیمات سرویس پیامک را بررسی کنید." });

        return Accepted(new { message = "کد تأیید ارسال شد.", expiresInSeconds = 300, resendAfterSeconds = 60 });
    }

    [AllowAnonymous]
    [EnableRateLimiting("RegistrationOtp")]
    [HttpPost("register-guardian-otp")]
    public async Task<IActionResult> RegisterGuardianOtp(
        [FromBody] RegisterGuardianOtpRequest request,
        CancellationToken cancellationToken)
    {
        var mobile = NormalizeMobile(request.Mobile);
        if (!IsValidMobile(mobile))
            return BadRequest(new { message = "شماره موبایل والد یا سرپرست معتبر نیست." });

        var sendResult = await _otpService.SendAsync(mobile, cancellationToken, "guardian");
        if (sendResult == OtpSendResult.CooldownActive)
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { code = "OTP_COOLDOWN", message = "برای ارسال مجدد کد والد، لطفاً ۶۰ ثانیه صبر کنید.", retryAfterSeconds = 60 });
        if (sendResult == OtpSendResult.SmsUnavailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "در حال حاضر امکان ارسال پیامک تأیید والد وجود ندارد." });

        return Accepted(new { message = "کد تأیید برای شماره والد ارسال شد.", expiresInSeconds = 300, resendAfterSeconds = 60 });
    }

    [AllowAnonymous]
    [EnableRateLimiting("RegistrationOtp")]
    [HttpPost("verify-otp")]
    public async Task<IActionResult> VerifyRegistration(
        [FromBody] VerifyRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        var mobile = NormalizeMobile(request.Mobile);
        if (!IsValidMobile(mobile) || string.IsNullOrWhiteSpace(request.Code) ||
            !Regex.IsMatch(request.Code, @"^\d{6}$"))
            return BadRequest(new { message = "اطلاعات تأیید شماره موبایل معتبر نیست." });

        if (string.IsNullOrWhiteSpace(request.FirstName) ||
            request.FirstName.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(request.LastName) ||
            request.LastName.Trim().Length > 100 ||
            request.BirthDate is null ||
            request.BirthDate.Value > GetTehranDate() ||
            !Enum.IsDefined(request.Gender) ||
            (!string.IsNullOrWhiteSpace(request.Password) &&
             (request.Password.Length < 10 || request.Password.Length > 128)) ||
            (!string.IsNullOrWhiteSpace(request.NationalIdentificationNumber) && request.NationalIdentificationNumber.Trim().Length > 30))
            return BadRequest(new { message = "نام، نام خانوادگی، جنسیت و تاریخ تولد را به‌درستی تکمیل کنید." });

        var nationalityId = request.NationalityId ?? await _context.Nationalities
            .Where(x => x.Code == "UNK" && x.Status == NationalityStatus.Active)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!nationalityId.HasValue || nationalityId.Value == Guid.Empty ||
            !await _context.Nationalities.AnyAsync(
                x => x.Id == nationalityId.Value && x.Status == NationalityStatus.Active,
                cancellationToken))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "ملیت پیش‌فرض سامانه در دسترس نیست؛ لطفاً با آموزشگاه تماس بگیرید." });

        var today = GetTehranDate();
        var birthDate = request.BirthDate.Value;
        var age = today.Year - birthDate.Year;
        if (birthDate > today.AddYears(-age)) age--;
        var isMinor = age < 18;
        var guardianMobile = NormalizeMobile(request.GuardianMobile);
        if (isMinor &&
            (string.IsNullOrWhiteSpace(request.GuardianFirstName) || request.GuardianFirstName.Trim().Length > 100 ||
             string.IsNullOrWhiteSpace(request.GuardianLastName) || request.GuardianLastName.Trim().Length > 100 ||
             !IsValidMobile(guardianMobile) || guardianMobile == mobile ||
             !request.GuardianGender.HasValue || !Enum.IsDefined(request.GuardianGender.Value) ||
             !request.GuardianRelationship.HasValue || !Enum.IsDefined(request.GuardianRelationship.Value) ||
             string.IsNullOrWhiteSpace(request.GuardianCode) || !Regex.IsMatch(request.GuardianCode, @"^\d{6}$")))
            return BadRequest(new { message = "برای افراد زیر ۱۸ سال، اطلاعات والد و کد تأیید شماره موبایل والد الزامی است." });

        var branch = await _context.Branches
            .Where(x => x.IsActive)
            .OrderBy(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (branch is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "در حال حاضر شعبه فعالی برای ایجاد حساب وجود ندارد. لطفاً با آموزشگاه تماس بگیرید." });

        var studentRole = await _context.Roles
            .SingleOrDefaultAsync(x => x.Name == "Student" && x.IsActive, cancellationToken);
        if (studentRole is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "نقش پایه هنرجو در سامانه پیکربندی نشده است." });

        if (isMinor && !await _otpService.VerifyAsync(guardianMobile, request.GuardianCode!, cancellationToken, "guardian"))
            return Unauthorized(new { code = "GUARDIAN_OTP_INVALID", message = "کد تأیید والد نادرست یا منقضی شده است." });

        if (!await _otpService.VerifyAsync(mobile, request.Code, cancellationToken))
            return Unauthorized(new { message = "کد تأیید نادرست، منقضی یا بیش از حد مجاز وارد شده است." });

        // Only reveal account-identity conflicts after the requester proves control of the mobile number.
        if (await _context.Users.AnyAsync(x => x.Mobile == mobile, cancellationToken))
            return Conflict(new { message = "این شماره موبایل قبلاً ثبت شده است. وارد حساب خود شوید." });

        var nationalId = string.IsNullOrWhiteSpace(request.NationalIdentificationNumber)
            ? "PENDING-" + Guid.NewGuid().ToString("N")
            : request.NationalIdentificationNumber.Trim();
        if (!nationalId.StartsWith("PENDING-", StringComparison.Ordinal) &&
            await _context.Users.AnyAsync(x => x.NationalIdentificationNumber == nationalId, cancellationToken))
            return Conflict(new { message = "این کد شناسایی قبلاً در سامانه ثبت شده است." });

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var user = Charbagh.Domain.Entities.Identity.User.Create(
                request.FirstName.Trim(),
                request.LastName.Trim(),
                mobile,
                string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
                nationalityId.Value,
                nationalId,
                request.Gender,
                string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim(),
                request.BirthDate,
                null,
                null);

            if (isMinor)
                user.SetGuardianConsent(request.GuardianFirstName!, request.GuardianLastName!, guardianMobile,
                    request.GuardianGender!.Value, request.GuardianRelationship!.Value);

            var temporaryPassword = string.IsNullOrWhiteSpace(request.Password)
                ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                : request.Password;
            var password = _passwordHasher.HashPassword(temporaryPassword);
            user.SetPassword(password.Hash, password.Salt);
            user.ConfirmMobile();
            user.Activate();

            var userBranch = UserBranch.Create(user.Id, branch.Id);
            userBranch.SetAsDefault();
            var userBranchRole = UserBranchRole.Create(userBranch.Id, studentRole.Id);

            _context.Users.Add(user);
            _context.UserBranches.Add(userBranch);
            _context.UserBranchRoles.Add(userBranchRole);
            await _context.SaveChangesAsync(cancellationToken);

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = Request.Headers["User-Agent"].ToString();
            if (userAgent.Length > 500)
                userAgent = userAgent[..500];

            var login = await _sender.Send(
                new LoginCommand(mobile, temporaryPassword, ipAddress, userAgent),
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return Ok(login);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Conflict(new { message = "اطلاعات این حساب هم‌زمان در سامانه ثبت شده است. دوباره تلاش کنید." });
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    [AllowAnonymous]
    [EnableRateLimiting("RegistrationOtp")]
    [HttpPost("request-login-otp")]
    public async Task<IActionResult> RequestLoginOtp(
        [FromBody] RegisterMobileRequest request,
        CancellationToken cancellationToken)
    {
        var mobile = NormalizeMobile(request.Mobile);
        if (!IsValidMobile(mobile))
            return BadRequest(new { message = "شماره موبایل معتبر نیست." });

        // Keep the response generic to avoid disclosing whether an account exists.
        var userExists = await _context.Users.AnyAsync(x => x.Mobile == mobile &&
            x.Status == UserStatus.Active && x.MobileConfirmed, cancellationToken);
        if (!userExists)
            return Accepted(new { message = "اگر حساب فعالی با این شماره وجود داشته باشد، کد ورود ارسال می‌شود.", expiresInSeconds = 300 });

        var result = await _otpService.SendAsync(mobile, cancellationToken, "login");
        if (result == OtpSendResult.CooldownActive)
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { code = "OTP_COOLDOWN", message = "برای ارسال مجدد کد ورود، لطفاً ۶۰ ثانیه صبر کنید.", retryAfterSeconds = 60 });
        if (result == OtpSendResult.SmsUnavailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "در حال حاضر امکان ارسال پیامک وجود ندارد." });

        return Accepted(new { message = "کد ورود ارسال شد.", expiresInSeconds = 300, resendAfterSeconds = 60 });
    }

    [AllowAnonymous]
    [EnableRateLimiting("RegistrationOtp")]
    [HttpPost("verify-login-otp")]
    public async Task<ActionResult<LoginResponse>> VerifyLoginOtp(
        [FromBody] VerifyLoginOtpRequest request,
        CancellationToken cancellationToken)
    {
        var mobile = NormalizeMobile(request.Mobile);
        if (!IsValidMobile(mobile) || string.IsNullOrWhiteSpace(request.Code) || !Regex.IsMatch(request.Code, @"^\d{6}$"))
            return BadRequest(new { message = "شماره موبایل یا کد ورود معتبر نیست." });

        var codeValid = await _otpService.VerifyAsync(mobile, request.Code, cancellationToken, "login");
        var user = await _context.Users.FirstOrDefaultAsync(x => x.Mobile == mobile &&
            x.Status == UserStatus.Active && x.MobileConfirmed, cancellationToken);
        if (!codeValid || user is null)
            return Unauthorized(new { message = "کد ورود نادرست، منقضی یا حساب کاربری غیرفعال است." });

        var branchContext = await _context.UserBranchRoles
            .Where(x => x.UserBranch.UserId == user.Id &&
                x.UserBranch.IsActive && x.UserBranch.Branch.IsActive &&
                x.IsActive && x.Role.IsActive)
            .OrderByDescending(x => x.UserBranch.IsDefault)
            .ThenBy(x => x.AssignedAt)
            .Select(x => new { BranchId = x.UserBranch.BranchId, RoleId = x.Id })
            .FirstOrDefaultAsync(cancellationToken);

        Guid? branchId = branchContext?.BranchId;
        Guid? roleId = branchContext?.RoleId;

        var accessToken = _jwtTokenGenerator.GenerateToken(
            user.Id, branchId, user.Mobile, user.FullName, user.SecurityStamp, roleId);
        var refreshTokenValue = _refreshTokenGenerator.Generate();
        var refreshDays = _configuration.GetValue<int?>("Jwt:RefreshTokenDays") ?? 30;
        var history = LoginHistory.Create(user.Id, mobile, true,
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: Request.Headers["User-Agent"].ToString());
        var refreshToken = RefreshToken.Create(
            user.Id, refreshTokenValue, DateTime.UtcNow.AddDays(refreshDays),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers["User-Agent"].ToString(), loginHistoryId: history.Id, branchId: branchId, userBranchRoleId: roleId);
        user.RecordLogin();
        _context.RefreshTokens.Add(refreshToken);
        _context.LoginHistories.Add(history);
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new LoginResponse(user.Id, branchId ?? Guid.Empty, roleId ?? Guid.Empty,
            user.FirstName, user.LastName, user.Mobile, user.FullName, accessToken, refreshTokenValue));
    }

    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginCommand command,
        CancellationToken cancellationToken)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers["User-Agent"].ToString();
        if (userAgent.Length > 500)
            userAgent = userAgent[..500];

        var result = await _sender.Send(
            command with { IpAddress = ipAddress, UserAgent = userAgent },
            cancellationToken);

        return Ok(result);
    }

    [Authorize]
    [HttpGet("profile")]
    public async Task<IActionResult> GetOwnProfile(CancellationToken cancellationToken)
    {
        var profile = await _context.Users.AsNoTracking()
            .Where(x => x.Id == _currentUser.UserId)
            .Select(x => new
            {
                x.Id, x.FirstName, x.LastName, x.Mobile, x.Email, x.Gender, x.BirthDate,
                x.Address, x.Bio, x.ProfileImageUrl, x.NationalIdentificationNumber, x.GuardianFirstName,
                x.GuardianLastName, x.GuardianMobile, x.GuardianGender,
                x.GuardianRelationship, x.GuardianMobileVerifiedAt,
                IsStudent = x.Student != null
            })
            .SingleOrDefaultAsync(cancellationToken);
        return profile is null ? NotFound() : Ok(profile);
    }

    [Authorize]
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateOwnProfile(
        [FromBody] UpdateOwnProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FirstName) || request.FirstName.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(request.LastName) || request.LastName.Trim().Length > 100 ||
            !Enum.IsDefined(request.Gender) || request.BirthDate is null ||
            request.BirthDate.Value > GetTehranDate() ||
            (request.Address?.Length > 500))
            return BadRequest(new { message = "نام، نام خانوادگی، جنسیت و تاریخ تولد را به‌درستی وارد کنید." });

        var user = await _context.Users.FirstOrDefaultAsync(x => x.Id == _currentUser.UserId, cancellationToken);
        if (user is null) return NotFound();
        if (user.BirthDate.HasValue && request.BirthDate != user.BirthDate)
            return Conflict(new { message = "تاریخ تولد پس از ثبت اولیه فقط در فرایند احراز هویت حضوری توسط آموزشگاه قابل اصلاح است." });

        var today = GetTehranDate();
        var age = today.Year - request.BirthDate.Value.Year;
        if (request.BirthDate.Value > today.AddYears(-age)) age--;
        if (age < 18 && !user.GuardianMobileVerifiedAt.HasValue)
            return Conflict(new { message = "برای تغییر تاریخ تولد به زیر ۱۸ سال، تأیید پیامکی والد الزامی است." });

        user.UpdateProfileInformation(request.FirstName, request.LastName,
            request.BirthDate, request.Gender, request.Address, request.Bio);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { user.Id, user.FirstName, user.LastName, user.Mobile, user.Gender, user.BirthDate, user.Address });
    }

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me()
    {
        return Ok(new
        {
            UserId = _currentUser.UserId,
            Mobile = _currentUser.Mobile,
            FullName = _currentUser.FullName,
            IsAuthenticated = _currentUser.IsAuthenticated
        });
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshTokenCommand command,
        CancellationToken cancellationToken)
    {
        var response = await _sender.Send(command, cancellationToken);
        return Ok(response);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(
        [FromBody] LogoutCommand command,
        CancellationToken cancellationToken)
    {
        await _sender.Send(command, cancellationToken);
        return NoContent();
    }


    [Authorize]
    [HttpGet("contexts")]
    public async Task<IActionResult> GetAvailableContexts(
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var contexts = await _context.UserBranches
            .AsNoTracking()
            .Where(userBranch =>
                userBranch.UserId == userId &&
                userBranch.IsActive &&
                userBranch.User.Status == UserStatus.Active &&
                userBranch.Branch.IsActive)
            .SelectMany(
                userBranch => userBranch.UserBranchRoles
                    .Where(userBranchRole =>
                        userBranchRole.IsActive &&
                        userBranchRole.Role.IsActive)
                    .Select(userBranchRole => new
                    {
                        branchId = userBranch.BranchId,
                        branchName = userBranch.Branch.Name,
                        userBranchRoleId = userBranchRole.Id,
                        roleId = userBranchRole.RoleId,
                        roleName = userBranchRole.Role.Name,
                        isDefaultBranch = userBranch.IsDefault
                    }))
            .OrderByDescending(x => x.isDefaultBranch)
            .ThenBy(x => x.branchName)
            .ThenBy(x => x.roleName)
            .ToListAsync(cancellationToken);

        return Ok(contexts);
    }

    [Authorize]
    [HttpPost("active-context")]
    public async Task<IActionResult> SetActiveContext(
        [FromBody] SetActiveContextRequest request,
        CancellationToken cancellationToken)
    {
        if (request.BranchId == Guid.Empty ||
            request.UserBranchRoleId == Guid.Empty)
            return BadRequest(new { message = "نقش یا شعبه انتخاب‌شده معتبر نیست." });

        var userId = _currentUser.UserId;
        var selected = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(userBranchRole =>
                userBranchRole.Id == request.UserBranchRoleId &&
                userBranchRole.UserBranch.UserId == userId &&
                userBranchRole.UserBranch.BranchId == request.BranchId &&
                userBranchRole.IsActive &&
                userBranchRole.Role.IsActive &&
                userBranchRole.UserBranch.IsActive &&
                userBranchRole.UserBranch.Branch.IsActive &&
                userBranchRole.UserBranch.User.Status == UserStatus.Active)
            .Select(userBranchRole => new
            {
                userBranchRole.Id,
                userBranchRole.UserBranch.BranchId,
                userBranchRole.UserBranch.User.Mobile,
                userBranchRole.UserBranch.User.FullName,
                userBranchRole.UserBranch.User.SecurityStamp
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (selected is null)
            return NotFound(new { message = "این نقش در شعبه انتخاب‌شده برای حساب شما فعال نیست." });

        var accessToken = _jwtTokenGenerator.GenerateToken(
            userId,
            selected.BranchId,
            selected.Mobile,
            selected.FullName,
            selected.SecurityStamp,
            selected.Id);

        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            // IsActive is a domain-computed property and is not mapped to SQL.
            // Query its persisted conditions directly so EF Core can translate them.
            var now = DateTime.UtcNow;
            var refreshSession = await _context.RefreshTokens.FirstOrDefaultAsync(x =>
                x.UserId == userId &&
                x.Token == request.RefreshToken &&
                x.ExpiresAt > now &&
                x.RevokedAt == null, cancellationToken);
            if (refreshSession is null)
                return Unauthorized(new { message = "نشست ورود معتبر نیست؛ دوباره وارد شوید." });
            refreshSession.SetContext(selected.BranchId, selected.Id);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Ok(new
        {
            accessToken,
            branchId = selected.BranchId,
            activeRoleId = selected.Id
        });
    }


    [Authorize]
    [HttpGet("sessions")]
    public async Task<IActionResult> GetMySessions(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var currentRefreshToken = Request.Headers["X-Refresh-Token"].ToString();
        Guid? currentLoginHistoryId = null;

        if (!string.IsNullOrWhiteSpace(currentRefreshToken))
        {
            currentLoginHistoryId = await _context.RefreshTokens
                .AsNoTracking()
                .Where(x => x.UserId == userId && x.Token == currentRefreshToken)
                .Select(x => x.LoginHistoryId)
                .SingleOrDefaultAsync(cancellationToken);
        }

        var now = DateTime.UtcNow;
        var sessions = await _context.LoginHistories
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.IsSuccessful)
            .OrderByDescending(x => x.LoginAt)
            .Select(x => new
            {
                id = x.Id,
                loginAt = x.LoginAt,
                logoutAt = x.LogoutAt,
                ipAddress = x.IpAddress,
                userAgent = x.UserAgent,
                deviceName = x.DeviceName,
                isActive = _context.RefreshTokens.Any(token =>
                    token.LoginHistoryId == x.Id &&
                    token.UserId == userId &&
                    token.ExpiresAt > now &&
                    token.RevokedAt == null),
                isCurrent = currentLoginHistoryId.HasValue && currentLoginHistoryId.Value == x.Id
            })
            .Take(50)
            .ToListAsync(cancellationToken);

        return Ok(sessions);
    }

    [Authorize]
    [HttpPost("sessions/{loginHistoryId:guid}/revoke")]
    public async Task<IActionResult> RevokeMySession(
        Guid loginHistoryId,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var history = await _context.LoginHistories.FirstOrDefaultAsync(
            x => x.Id == loginHistoryId && x.UserId == userId && x.IsSuccessful,
            cancellationToken);
        if (history is null)
            return NotFound(new { message = "نشست موردنظر پیدا نشد." });

        var now = DateTime.UtcNow;
        var tokens = await _context.RefreshTokens
            .Where(x => x.UserId == userId && x.LoginHistoryId == loginHistoryId &&
                x.ExpiresAt > now && x.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
            token.Revoke();

        history.RecordLogout();
        await _context.SaveChangesAsync(cancellationToken);

        var currentToken = Request.Headers["X-Refresh-Token"].ToString();
        var isCurrent = !string.IsNullOrWhiteSpace(currentToken) &&
            await _context.RefreshTokens.AnyAsync(x =>
                x.UserId == userId && x.Token == currentToken &&
                x.LoginHistoryId == loginHistoryId, cancellationToken);

        return Ok(new { revoked = tokens.Count, isCurrent });
    }

    [Authorize]
    [HttpPost("sessions/revoke-all")]
    public async Task<IActionResult> RevokeAllMySessions(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var user = await _context.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null) return NotFound();

        var now = DateTime.UtcNow;
        var tokens = await _context.RefreshTokens
            .Where(x => x.UserId == userId && x.ExpiresAt > now && x.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
            token.Revoke();

        var historyIds = tokens
            .Where(x => x.LoginHistoryId.HasValue)
            .Select(x => x.LoginHistoryId!.Value)
            .Distinct()
            .ToArray();

        if (historyIds.Length > 0)
        {
            var histories = await _context.LoginHistories
                .Where(x => x.UserId == userId && historyIds.Contains(x.Id))
                .ToListAsync(cancellationToken);
            foreach (var history in histories)
                history.RecordLogout();
        }

        user.RegenerateSecurityStamp();
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { revokedSessions = historyIds.Length, revokedTokens = tokens.Count });
    }

    [HttpGet("current-branch")]
    public IActionResult GetCurrentBranch(
        [FromServices] ICurrentBranch currentBranch)
    {
        return Ok(new
        {
            currentBranch.BranchId,
            currentBranch.HasBranch
        });
    }

    private static string NormalizeMobile(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var normalized = value.Trim()
            .Replace("۰", "0").Replace("۱", "1").Replace("۲", "2")
            .Replace("۳", "3").Replace("۴", "4").Replace("۵", "5")
            .Replace("۶", "6").Replace("۷", "7").Replace("۸", "8")
            .Replace("۹", "9").Replace("٠", "0").Replace("١", "1")
            .Replace("٢", "2").Replace("٣", "3").Replace("٤", "4")
            .Replace("٥", "5").Replace("٦", "6").Replace("٧", "7")
            .Replace("٨", "8").Replace("٩", "9");

        return normalized;
    }

    private static bool IsValidMobile(string mobile)
        => Regex.IsMatch(mobile, @"^09\d{9}$");
    private static DateOnly GetTehranDate()
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        }
        catch (TimeZoneNotFoundException) { return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3.5)); }
        catch (InvalidTimeZoneException) { return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3.5)); }
    }


}

public sealed record RegisterMobileRequest(string Mobile);
public sealed record UpdateOwnProfileRequest(string FirstName, string LastName, Gender Gender, DateOnly? BirthDate, string? Address, string? Bio = null);

public sealed record RegisterGuardianOtpRequest(string Mobile);
public sealed record VerifyLoginOtpRequest(string Mobile, string Code);

public sealed record VerifyRegistrationRequest(
    string Mobile,
    string Code,
    string FirstName,
    string LastName,
    string? Password,
    Guid? NationalityId,
    string? NationalIdentificationNumber,
    Gender Gender,
    string? Email,
    DateOnly? BirthDate,
    string? Address,
    string? GuardianFirstName,
    string? GuardianLastName,
    string? GuardianMobile,
    Gender? GuardianGender,
    StudentParentRelationship? GuardianRelationship,
    string? GuardianCode);

public sealed record SetActiveContextRequest(Guid BranchId, Guid UserBranchRoleId, string? RefreshToken = null);

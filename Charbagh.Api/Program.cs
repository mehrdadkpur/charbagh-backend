using Charbagh.Api.Authorization;
using Charbagh.Application;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.DependencyInjection;
using Charbagh.Infrastructure.Security;
using Charbagh.Infrastructure.Setup;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Text;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Infrastructure.Sms;
using Charbagh.Api.Services;

const string FrontendCorsPolicy = "FrontendCors";
var builder = WebApplication.CreateBuilder(args);
var allowedFrontendOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? ["http://localhost:3000"];
var jwtSettings =builder.Configuration.GetSection("Jwt").Get<JwtSettings>()?? throw new InvalidOperationException("JWT settings are not configured.");

// Services
builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        policy
            .WithOrigins(allowedFrontendOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddControllers();
builder.Services.AddHostedService<ExpenseRecurrenceHostedService>();
builder.Services.AddHostedService<LessonAssignmentExpiryHostedService>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("RegistrationOtp", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT access token."
    });

    options.AddSecurityDefinition("BranchId", new OpenApiSecurityScheme
    {
        Name = "X-Branch-Id",
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "شناسه شعبه فعال"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "BranchId"
                }
            },
            Array.Empty<string>()
        }
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});
builder.Services.Configure<JwtSettings>(
builder.Configuration.GetSection("Jwt"));
builder.Services.AddHttpContextAccessor();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var knownProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>();
    foreach (var proxy in knownProxies)
    {
        if (IPAddress.TryParse(proxy, out var address))
            options.KnownProxies.Add(address);
    }
});

builder.Services.AddSingleton(jwtSettings);
builder.Services.AddSingleton<IAuthorizationPolicyProvider,PermissionPolicyProvider>();
builder.Services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
builder.Services.AddScoped<IAuthorizationHandler,PermissionAuthorizationHandler>();
builder.Services.AddScoped<TeacherOwnershipGuard>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<ISmsSender>(serviceProvider =>
{
    var logger = serviceProvider.GetRequiredService<ILogger<DevelopmentSmsSender>>();
    var useDevelopmentSender = builder.Environment.IsDevelopment() &&
        string.Equals(builder.Configuration["Sms:Provider"], "DevelopmentLog", StringComparison.OrdinalIgnoreCase);
    return useDevelopmentSender
        ? new DevelopmentSmsSender(logger)
        : new UnavailableSmsSender();
});
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,

            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,

            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),

            ClockSkew = TimeSpan.Zero
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userIdValue = context.Principal?
                    .FindFirst(ClaimTypes.NameIdentifier)?.Value;
                var tokenStamp = context.Principal?
                    .FindFirst("security_stamp")?.Value;

                if (!Guid.TryParse(userIdValue, out var userId) ||
                    string.IsNullOrWhiteSpace(tokenStamp))
                {
                    context.Fail("Invalid authentication token.");
                    return;
                }

                var userRepository = context.HttpContext.RequestServices
                    .GetRequiredService<IUserRepository>();

                var cancellationToken = context.HttpContext.RequestAborted;
                var currentStamp = await userRepository.GetSecurityStampByIdAsync(
                    userId,
                    cancellationToken);

                if (!string.Equals(
                    currentStamp,
                    tokenStamp,
                    StringComparison.Ordinal))
                {
                    context.Fail("This session is no longer valid. Please sign in again.");
                    return;
                }

                var user = await userRepository.GetByIdAsync(userId, cancellationToken);
                if (user is null || user.Status != UserStatus.Active)
                {
                    context.Fail("This user account is not active.");
                    return;
                }

                // Account-only sessions are valid, but they must not carry a branch-role claim.
                var branchIdValue = context.Principal?
                    .FindFirst("branch_id")?.Value;
                var userBranchRoleIdValue = context.Principal?
                    .FindFirst("user_branch_role_id")?.Value;

                if (string.IsNullOrWhiteSpace(branchIdValue))
                {
                    if (!string.IsNullOrWhiteSpace(userBranchRoleIdValue))
                        context.Fail("A branch role cannot be used without a branch context.");

                    return;
                }

                if (!Guid.TryParse(branchIdValue, out var branchId) || branchId == Guid.Empty ||
                    !Guid.TryParse(userBranchRoleIdValue, out var userBranchRoleId) ||
                    userBranchRoleId == Guid.Empty)
                {
                    context.Fail("Invalid branch role context in authentication token.");
                    return;
                }

                var permissionChecker = context.HttpContext.RequestServices
                    .GetRequiredService<IPermissionChecker>();

                var hasActiveRole = await permissionChecker.HasActiveRoleAsync(
                    userId, branchId, userBranchRoleId, cancellationToken);

                if (!hasActiveRole)
                {
                    context.Fail("The branch role in this session is no longer active.");
                }
            }
        };
    });

var app = builder.Build();

await using var scope = app.Services.CreateAsyncScope();

var services = scope.ServiceProvider;

await services.GetRequiredService<PermissionSeeder>().SeedAsync();

await services.GetRequiredService<NationalitySeeder>().SeedAsync();

await services.GetRequiredService<RoleSeeder>().SeedAsync();

await services.GetRequiredService<StudentRoleSeeder>().SeedAsync();

await services.GetRequiredService<RolePermissionSeeder>().SeedAsync();

if (args.Contains("--bootstrap-admin", StringComparer.OrdinalIgnoreCase))
{
    var password = Environment.GetEnvironmentVariable(
        "CHARBAGH_BOOTSTRAP_ADMIN_PASSWORD");

    if (string.IsNullOrWhiteSpace(password))
    {
        throw new InvalidOperationException(
            "Set CHARBAGH_BOOTSTRAP_ADMIN_PASSWORD before bootstrapping.");
    }

    var bootstrapper = scope.ServiceProvider
        .GetRequiredService<InitialAdminBootstrapper>();

    await bootstrapper.BootstrapAsync( password, CancellationToken.None);

    Console.WriteLine("Initial administrator created successfully.");

    return;
}

// Middleware
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseForwardedHeaders();
app.UseRouting();
app.UseRateLimiter();
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseCors(FrontendCorsPolicy);
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
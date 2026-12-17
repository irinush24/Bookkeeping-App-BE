using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Bookshop_App_BE.Auth;
using Bookshop_App_BE.Email;
using Bookshop_App_BE.ErrorHandling;
using BookshopApp.Repository;
using BookshopApp.Services;
using BookshopApp.Services.Email;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
.AddCookie(options =>
{
    options.Cookie.Name = "bookshop.auth";
    options.Cookie.HttpOnly = true;
    // The React app runs on another site (http://localhost:5173 locally), so the cookie must be cross-site.
    options.Cookie.SameSite = SameSiteMode.None;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;

    // This is an API: answer with status codes instead of redirecting to a login page.
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
    options.Events.OnValidatePrincipal = UserPrincipal.ValidateAsync;
});

// Data Protection encrypts the auth cookie. Its keys live in memory/the user profile by default, so in a container
// every restart would sign everyone out; DataProtection:KeysPath points them at a persistent volume.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("BookshopApp");
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddBookshopDatabase(builder.Configuration);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
// The React app's address(es); override with Cors__AllowedOrigins__0 etc. when deployed.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
    {
        policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
    });
});

builder.Services.AddSingleton(builder.Configuration.GetSection("Admin").Get<AdminOptions>() ?? new AdminOptions());
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IBookService, BookService>();
builder.Services.AddScoped<IRequestService, RequestService>();
builder.Services.AddScoped<ILoanService, LoanService>();
builder.Services.AddScoped<IGenreService, GenreService>();
builder.Services.AddScoped<IRefundService, RefundService>();
builder.Services.AddScoped<IStatsService, StatsService>();
builder.Services.AddSingleton(TimeProvider.System);

// Emails are queued by the services and sent in the background; without Email:Smtp:Host they only go to the log.
var emailOptions = builder.Configuration.GetSection("Email").Get<EmailOptions>() ?? new EmailOptions();
builder.Services.AddSingleton(emailOptions);
builder.Services.AddSingleton<ChannelEmailOutbox>();
builder.Services.AddSingleton<IEmailOutbox>(sp => sp.GetRequiredService<ChannelEmailOutbox>());
if (emailOptions.SendsRealEmail)
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
else
    builder.Services.AddSingleton<IEmailSender, LogEmailSender>();
builder.Services.AddScoped<INotifications, Notifications>();
builder.Services.AddScoped<ILoanReminderService, LoanReminderService>();
builder.Services.AddHostedService<EmailDeliveryWorker>();
builder.Services.AddHostedService<LoanReminderWorker>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ServiceExceptionHandler>();

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    // Used by the container; locally run dotnet ef database update instead.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<BookshopDbContext>().Database.MigrateAsync();
}

if (app.Configuration.GetValue<bool>("Seed:SampleBooks"))
{
    // Needs the database to be migrated first (Database:MigrateOnStartup or dotnet ef database update).
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<BookshopDbContext>();
    var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();
    await SampleData.SeedBooksAsync(db, time.GetUtcNow().UtcDateTime);
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    // Swagger sends the X-Requested-With header like the React app does, so POST/PUT/DELETE pass the check
    app.UseSwaggerUI(options => options.UseRequestInterceptor(
        "(request) => { request.headers['X-Requested-With'] = 'XMLHttpRequest'; return request; }"));
}

app.UseCors("AllowReactApp");
app.UseRequestedWithHeaderCheck();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.Run();

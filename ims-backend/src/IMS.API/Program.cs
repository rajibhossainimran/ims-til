using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using IMS.API.Controllers.Identity;
using IMS.API.Middleware;
using IMS.API.Services;
using IMS.Application;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Imports;
using IMS.Infrastructure;
using IMS.Infrastructure.Persistence;
using IMS.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// The one-time commands print a short result; SQL logs would bury it.
if (args.Any(a => a.StartsWith("--migrate-", StringComparison.OrdinalIgnoreCase) || a.StartsWith("--seed-", StringComparison.OrdinalIgnoreCase)
        || a.StartsWith("--import-", StringComparison.OrdinalIgnoreCase)))
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "IMS API", Version = "v1" });
    c.CustomSchemaIds(type => type.FullName);
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT token (Bearer prefix is added automatically)",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    c.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        { new OpenApiSecuritySchemeReference("Bearer", doc, null), new List<string>() }
    });
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Per-IP limit on password and token endpoints; account lockout alone does not stop password spraying.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthController.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("SecuritySettings:AuthRequestsPerMinute", 30),
            Window = TimeSpan.FromMinutes(1)
        }));
});

var signingKey = TokenService.GetSigningKey(builder.Configuration);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["JwtSettings:Issuer"],
        ValidAudience = builder.Configuration["JwtSettings:Audience"],
        IssuerSigningKey = signingKey
    };
});
builder.Services.AddAuthorization();

const string CorsPolicy = "Frontend";
builder.Services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyMethod()
    .AllowAnyHeader()
    .WithExposedHeaders("Content-Disposition")));

var app = builder.Build();

if (args.Contains("--migrate-database", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    var initialiser = scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();
    await initialiser.MigrateDatabaseAsync();
    await initialiser.SeedAsync();
    // Technicians from the sheet kept with the code; existing users are left as they are.
    // Next to the published application (seed folder), or in the source tree.
    var sheet = app.Configuration["SeedTechnicians:File"]
        ?? new[] { Path.Combine("seed", "technicians.xlsx"), Path.Combine("..", "..", "docs", "data", "technicians.xlsx") }
            .Select(p => Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, p))).FirstOrDefault(File.Exists) ?? "";
    if (File.Exists(sheet))
        PrintTechnicians(await scope.ServiceProvider.GetRequiredService<TechnicianSeeder>()
            .SeedAsync(await File.ReadAllBytesAsync(sheet), app.Configuration["SeedTechnicians:Password"]));
    return;
}

if (args.Contains("--seed-defaults", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>().SeedAsync();
    var seeded = await scope.ServiceProvider.GetRequiredService<DefaultsSeeder>().SeedAsync(app.Configuration["SeedDefaults:Password"]);
    Console.WriteLine($"Roles added: {seeded.Roles.Count}, sub-stores added: {seeded.Stores.Count}, approval setups added: {seeded.Approvals.Count}");
    Console.WriteLine(seeded.Users.Count == 0 ? "No users added." : "New users. Note the passwords now, they are not shown again:");
    foreach (var (username, role, password) in seeded.Users)
        Console.WriteLine($"  {username,-12} {password,-14} {role}");
    return;
}

var technicianIndex = Array.IndexOf(args, "--seed-technicians");
if (technicianIndex >= 0)
{
    var path = args.ElementAtOrDefault(technicianIndex + 1)
        ?? throw new ArgumentException("Usage: --seed-technicians <file.xlsx>");
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>().SeedAsync();
    PrintTechnicians(await scope.ServiceProvider.GetRequiredService<TechnicianSeeder>()
        .SeedAsync(await File.ReadAllBytesAsync(path), app.Configuration["SeedTechnicians:Password"]));
    return;
}

var auditIndex = Array.IndexOf(args, "--import-audit");
if (auditIndex >= 0)
{
    if (args.Length < auditIndex + 2)
        throw new ArgumentException("Usage: --import-audit <file.xlsx> [--with-stock]");
    var content = await File.ReadAllBytesAsync(args[auditIndex + 1]);
    var withStock = args.Contains("--with-stock", StringComparer.OrdinalIgnoreCase);
    var sheet = StockSheet.Parse(content);
    if (withStock && (sheet.Year == null || sheet.Month == null))
        throw new InvalidDataException("The title of the sheet does not name its month and year.");

    using var scope = app.Services.CreateScope();
    var importer = scope.ServiceProvider.GetRequiredService<StockSheetImporter>();
    var passive = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Categories.Single(c => c.Code == "PASSIVE").Id;
    var preview = await importer.PreviewAsync(sheet, default);
    var assumed = preview.Rows.Where(r => r.ItemId == null && r.CategoryId == null).ToList();
    var imported = await importer.ImportAsync(new ImportStockCommand
    {
        Content = content,
        WithStock = withStock,
        Year = sheet.Year ?? 0,
        Month = sheet.Month ?? 0,
        Categories = assumed.ToDictionary(r => r.Line, _ => passive)
    }, default);
    Console.WriteLine($"Items added: {imported.ItemsAdded}, sub-stores added: {imported.StoresAdded}, lots added: {imported.LotsAdded}, " +
        $"main store value: {imported.MainValue:N2}, sub-store value: {imported.SubValue:N2}");
    if (assumed.Count > 0)
        Console.WriteLine("Added as Passive, check these on the Items page: " + string.Join(", ", assumed.Select(r => r.Name)));
    return;
}

var importIndex = Array.IndexOf(args, "--import-items");
if (importIndex >= 0)
{
    var path = args.ElementAtOrDefault(importIndex + 1)
        ?? throw new ArgumentException("Usage: --import-items <file.csv>");
    using var scope = app.Services.CreateScope();
    var added = await scope.ServiceProvider.GetRequiredService<ItemCsvImporter>().ImportAsync(await File.ReadAllLinesAsync(path));
    Console.WriteLine($"{added} items imported.");
    return;
}

var openingIndex = Array.IndexOf(args, "--import-opening");
if (openingIndex >= 0)
{
    if (args.Length < openingIndex + 3 ||
        !DateOnly.TryParseExact(args[openingIndex + 2], "yyyy-MM-dd", out var monthEnd))
        throw new ArgumentException("Usage: --import-opening <file.csv> <month end, yyyy-MM-dd>");
    using var scope = app.Services.CreateScope();
    var lots = await scope.ServiceProvider.GetRequiredService<OpeningStockImporter>()
        .ImportAsync(await File.ReadAllLinesAsync(args[openingIndex + 1]), monthEnd);
    Console.WriteLine($"{lots} opening lots imported.");
    return;
}

// Behind a reverse proxy on the same machine (nginx on Linux): take the user's real address and scheme from it, so the
// sign-in rate limit and the audit log see each user and not the proxy. Only the local proxy is trusted.
app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto });

app.UseMiddleware<ExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHttpsRedirection();
}

// A deployment can serve the built web application from wwwroot, so one site holds both and needs no CORS.
var webApp = File.Exists(Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html"));
// Built files have the content hash in their names; index.html must be fetched again after every deployment.
var webFiles = new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
        c.File.Name == "index.html" ? "no-cache" : c.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "public, max-age=3600"
};
if (webApp)
{
    app.UseDefaultFiles();
    app.UseStaticFiles(webFiles);
}

app.UseCors(CorsPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
if (webApp)
{
    // Unknown API addresses stay 404; every other address is a page of the web application.
    app.Map("/api/{**rest}", () => Results.NotFound());
    app.MapFallbackToFile("index.html", webFiles);
}

app.Run();

static void PrintTechnicians(TechnicianSeeder.Result seeded)
{
    Console.WriteLine($"Technicians: role {(seeded.RoleAdded ? "added" : "already there")}, users added: {seeded.Users.Count}, already there: {seeded.Existing.Count}, store assignments added: {seeded.StoresAssigned}");
    foreach (var note in seeded.Notes)
        Console.WriteLine("  " + note);
    foreach (var (username, fullName, password) in seeded.Users)
        Console.WriteLine($"  {username,-10} {password,-14} {fullName}");
}

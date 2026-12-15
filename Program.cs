using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using FabricaWebRender.Services;

var builder = WebApplication.CreateBuilder(args);

// Adicionar serviços ao container (MVC)
builder.Services.AddControllersWithViews();
builder.Services.AddTransient<SupabaseEstoqueService>();
builder.Services.AddTransient<AmostrasMicrobiaService>();
builder.Services.AddTransient<GerenciadorAuthService>();
builder.Services.AddTransient<GerenciadorEstoqueService>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Amostras/Login";
        options.Cookie.Name = "FabricaWeb.Amostras";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthentication()
    .AddCookie(GerenciadorAuthService.AuthenticationScheme, options =>
    {
        options.LoginPath = "/Gerenciador/Login";
        options.Cookie.Name = "FabricaWeb.Gerenciador";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Gerenciador", policy =>
    {
        policy.AddAuthenticationSchemes(GerenciadorAuthService.AuthenticationScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(GerenciadorAuthService.AccessClaim, "true");
    });
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("amostras-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            "amostras-login",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 5,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(15)
            }));
    options.AddPolicy("gerenciador-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 5,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(15)
            }));
    options.AddPolicy("gerenciador-password-recovery", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 3,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(15)
            }));
    options.AddPolicy("gerenciador-password-update", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 5,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(15)
            }));
});

var supabaseUrl = builder.Configuration["Supabase:Url"];
if (!Uri.TryCreate(supabaseUrl, UriKind.Absolute, out var supabaseBaseUri) ||
    supabaseBaseUri.Scheme != Uri.UriSchemeHttps)
{
    throw new InvalidOperationException("Supabase:Url must be an absolute HTTPS URL.");
}

var supabasePublishableKey = builder.Configuration["Supabase:PublishableKey"];
if (string.IsNullOrWhiteSpace(supabasePublishableKey))
{
    throw new InvalidOperationException("Supabase:PublishableKey is not configured.");
}

builder.Services.AddHttpClient("Supabase", client =>
{
    client.BaseAddress = new Uri(supabaseBaseUri, "rest/v1/");
    client.DefaultRequestHeaders.Add("apikey", supabasePublishableKey);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", supabasePublishableKey);
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
});

builder.Services.AddHttpClient("SupabaseAuth", client =>
{
    client.BaseAddress = new Uri(supabaseBaseUri, "auth/v1/");
    client.DefaultRequestHeaders.Add("apikey", supabasePublishableKey);
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
});

var app = builder.Build();

// Configurar o pipeline de requisições HTTP
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

// Substituído para compatibilidade total com .NET 8 no Render
app.UseStaticFiles();

app.UseRouting();

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
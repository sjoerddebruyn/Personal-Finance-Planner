using FinanceApp.Data;
using FinanceApp.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// 1. Authentication: "who are you?" We use a cookie. After sign-in the server writes an
//    encrypted cookie holding the customer's claims (id, name, email); the browser sends it
//    back on every request and the cookie handler turns it into HttpContext.User.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Auth/Login";          // where signed-out visitors are sent
        options.LogoutPath = "/Auth/Logout";
        options.AccessDeniedPath = "/Auth/Login";
        options.Cookie.Name = "FinanceApp.Auth";
        options.Cookie.HttpOnly = true;             // JavaScript can't read it
        options.Cookie.SameSite = SameSiteMode.Lax; // not sent on cross-site form posts
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;           // each visit pushes the expiry forward

        // Runs on every request that carries the cookie. Throw the cookie away instead of
        // trusting it if the customer was deleted, or if their password changed since this
        // cookie was issued (the stamp no longer matches; see CustomerAuth.PasswordStamp).
        options.Events.OnValidatePrincipal = async context =>
        {
            var id = context.Principal?.GetCustomerId() ?? 0;
            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var customer = id == 0 ? null : await db.Customers
                .Where(c => c.Id == id)
                .Select(c => new { c.PasswordHash })
                .FirstOrDefaultAsync();
            // Cookies from before passwords existed have no stamp claim; treat that as "".
            var cookieStamp = context.Principal?.FindFirst(CustomerAuth.PasswordStampClaim)?.Value ?? "";
            if (customer == null || cookieStamp != CustomerAuth.PasswordStamp(customer.PasswordHash))
            {
                context.RejectPrincipal();
                await CustomerAuth.SignOutAsync(context.HttpContext);
            }
        };
    });

// 2. Authorization: "are you allowed in?" Every page in these folders requires a signed-in
//    customer. Signed-out visitors are redirected to LoginPath with ?ReturnUrl=...
builder.Services.AddAuthorization();
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/Dashboard");
    options.Conventions.AuthorizeFolder("/Accounts");
    options.Conventions.AuthorizeFolder("/Statements");
    options.Conventions.AuthorizeFolder("/Goals");
    options.Conventions.AuthorizeFolder("/Forecast");
});

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(builder.Configuration.GetConnectionString("Default")));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

// Order matters: first work out who the user is (read the cookie), then check what they may do.
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();

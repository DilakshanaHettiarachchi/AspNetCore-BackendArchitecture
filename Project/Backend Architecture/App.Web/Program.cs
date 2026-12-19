using DatabaseAccess.Persistence;
using FluentValidation;
using Infrastructures.Storage;
using Microsoft.EntityFrameworkCore;
using SharedDomain.Validators;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddControllersWithViews();

#region Services
builder.Services.AddSingleton<Infrastructures.Services.ICachedPageService, Infrastructures.Services.CachedPageService>();
builder.Services.AddSingleton<Infrastructures.Services.IMasterDataStoreService, Infrastructures.Services.MasterDataStoreService>();
builder.Services.AddSingleton<Infrastructures.Services.IApplicationManagementService, Infrastructures.Services.ApplicationManagementService>();

string applicationWALPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "Application_WAL_Queue");
builder.Services.AddSingleton(new ApplicationRollingDiskWALQueue(applicationWALPath)); ///Application WAL Queue

builder.Services.AddValidatorsFromAssemblyContaining<ApplicationRegisterValidator>();

builder.Services.AddHostedService<Infrastructures.Services.ApplicationBootupService>();
builder.Services.AddSingleton<IHostedService, Infrastructures.Services.ApplicationIngestionBackgroundService>();
builder.Services.AddDataProtection();
#endregion

var app = builder.Build();

// Configure the HTTP request pipeline.
//Development environment
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();
app.MapControllerRoute(name: "default", pattern: "{controller=home}/{action=index}/{id?}");
app.Run();

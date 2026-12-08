using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.AniList;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Aris.Moe.Anime.Grid.DataAccess.Postgresql;
using Aris.Moe.Anime.Grid.DataAccess.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddAuthentication("Cookies").AddCookie("Cookies");
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddGridDataAccess();
builder.Services.AddOfflineAnimeRepository();
builder.Services.AddAniListPopularity();
builder.Services.AddAnimeRestrictionSerializers();

if (builder.Environment.IsDevelopment())
{
    var connection = new SqliteConnection("DataSource=:memory:");
    connection.Open();
    builder.Services.AddSingleton(connection);
    builder.Services.AddDbContext<GridDbContext, SqliteGridDbContext>(options =>
        options.UseSqlite(connection));
}
else
{
    builder.Services.AddDbContext<GridDbContext, PostgresGridDbContext>(options =>
        options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
}

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
    if (app.Environment.IsDevelopment())
    {
        db.Database.EnsureCreated();
    }
    else
    {
        db.Database.Migrate();
    }
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
using Idempotency.Data;
using Idempotency.helper;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<AppDbContext>(opts =>
    opts.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDistributedMemoryCache();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/api/mw"), branch =>
{
    branch.UseIdempotency(opts =>
    {
        opts.HeaderName = "Idempotency-Key";
        opts.Ttl = TimeSpan.FromHours(24);
        opts.Methods = new[] { "POST", "PUT", "PATCH", "DELETE" };
    });
});


app.MapControllers();

app.Run();

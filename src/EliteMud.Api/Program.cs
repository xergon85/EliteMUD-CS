using EliteMud.Api;
using EliteMud.Api.Endpoints;
using EliteMud.Application;
using EliteMud.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddData(DatabaseSettings.ConnectionString(builder.Configuration, builder.Environment));
builder.Services.AddApplication();

var app = builder.Build();

if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.UseHttpsRedirection();
app.MapAccountEndpoints();

app.Run();

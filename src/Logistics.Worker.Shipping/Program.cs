using Logistics.Modules.Shipping;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddShippingModule(builder.Configuration);

var host = builder.Build();
host.Run();

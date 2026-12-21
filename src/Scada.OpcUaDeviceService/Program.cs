using Scada.OpcUaDeviceService.Hosting;

var app = OpcUaDeviceServiceHost.Build(OpcUaDeviceServiceHost.CreateBuilder(args));
app.Run();

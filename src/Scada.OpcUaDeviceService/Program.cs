using Scada.OpcUaDeviceService;

var app = OpcUaDeviceServiceHost.Build(OpcUaDeviceServiceHost.CreateBuilder(args));
app.Run();

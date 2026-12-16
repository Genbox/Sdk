using GenboxPublicNamespace;

//#if (web)
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
WebApplication app = builder.Build();

app.MapGet("/", (string? name) => name is null ? "Hello from GenboxRawProjectName!" : Greeting.Create(name));
await app.RunAsync().ConfigureAwait(false);
//#else
string greeting = args.Length == 0 ? "Hello from GenboxRawProjectName!" : Greeting.Create(string.Join(' ', args));
Console.WriteLine(greeting);
//#endif
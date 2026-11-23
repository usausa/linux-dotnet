namespace Example.Video4Linux2.AvaloniaApp;

using BunnyTail.DependencyInjection;

using Example.Video4Linux2.AvaloniaApp.Settings;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Smart.Avalonia;

public static class ApplicationExtensions
{
    //--------------------------------------------------------------------------------
    // Components
    //--------------------------------------------------------------------------------

    public static HostApplicationBuilder ConfigureContainer(this HostApplicationBuilder builder)
    {
        builder.ConfigureContainer(new GeneratedServiceProviderFactory(static options => options.TrackTransientDisposables = false));

        return builder;
    }

    public static HostApplicationBuilder ConfigureComponents(this HostApplicationBuilder builder)
    {
        builder.Services.AddAvaloniaServices();
        builder.Services.AddSingleton<IReactiveMessenger>(ReactiveMessenger.Default);
        builder.Services.AddOptions<CameraSetting>().BindConfiguration("Camera");
        builder.Services.AddSingleton(static p => p.GetRequiredService<IOptions<CameraSetting>>().Value);
        builder.Services.AddOptions<DetectSetting>().BindConfiguration("Detect");
        builder.Services.AddSingleton(static p => p.GetRequiredService<IOptions<DetectSetting>>().Value);
        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddTransient<MainWindowViewModel>();

        return builder;
    }

    //--------------------------------------------------------------------------------
    // Startup
    //--------------------------------------------------------------------------------

    public static async ValueTask StartApplicationAsync(this IHost host)
    {
        // Start host
        await host.StartAsync().ConfigureAwait(false);
    }

    public static async ValueTask ExitApplicationAsync(this IHost host)
    {
        // Stop host
        await host.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        host.Dispose();
    }
}

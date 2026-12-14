using Avalonia;
using Avalonia.Headless;
using MidwayOverlay;

[assembly: AvaloniaTestApplication(typeof(MidwayOverlay.UI.Tests.TestAppBuilder))]

namespace MidwayOverlay.UI.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false,
            })
            .WithInterFont();
}

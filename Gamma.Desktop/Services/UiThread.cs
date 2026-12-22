using Avalonia.Threading;

namespace Gamma.Desktop.Services;

internal static class UiThread
{
    public static void Run(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }
}

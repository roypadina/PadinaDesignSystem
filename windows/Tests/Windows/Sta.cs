using System.Windows.Threading;

namespace PadinaKit.Tests;

internal static class Sta
{
    private static readonly Lazy<Dispatcher> UiThread = new(Start);

    internal static void Run(Action test) => UiThread.Value.Invoke(test);

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }
}

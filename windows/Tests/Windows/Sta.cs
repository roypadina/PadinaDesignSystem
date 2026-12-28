using System.Windows.Threading;
using Xunit.Sdk;
using Xunit.v3;

// The tests share one UI thread and one look; a picture waits on that thread, and another test would switch the look meanwhile.
[assembly: Parallelization(Mode = ParallelMode.None)]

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

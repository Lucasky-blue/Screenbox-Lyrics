using System.Runtime.InteropServices;
using Windows.System;

namespace Screenbox.Core.Tests.Helpers;

public static partial class DispatcherQueueTestHelper
{
    /// <summary>Runs an async non-XAML test on a live dedicated dispatcher.</summary>
    public static async Task RunAsync(Func<Task> action)
    {
        var controller = DispatcherQueueController.CreateOnDedicatedThread();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = new TestDispatcherContext(controller.DispatcherQueue);
        async Task RunTestAsync()
        {
            try
            {
                await action();
                completion.TrySetResult();
            }
            catch (Exception ex) { completion.TrySetException(ex); }
        }
        context.Post(_ => { _ = RunTestAsync(); }, null);
        try { await completion.Task.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false); }
        finally { await controller.ShutdownQueueAsync(); }
    }

    private sealed class TestDispatcherContext(DispatcherQueue queue) : SynchronizationContext
    {
        public override SynchronizationContext CreateCopy() => this;

        public override void Post(SendOrPostCallback callback, object? state)
        {
            queue.TryEnqueue(() =>
            {
                // Native dispatcher callbacks do not install a SynchronizationContext.
                // Reinstall it on every continuation, not only the first callback.
                SetSynchronizationContext(this);
                callback(state);
            });
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int dwSize;
        public int threadType;
        public int apartmentType;
    }

    [LibraryImport("CoreMessaging.dll")]
    private static partial int CreateDispatcherQueueController(
        DispatcherQueueOptions options,
        out nint dispatcherQueueController);

    public static void EnsureDispatcherQueue()
    {
        if (DispatcherQueue.GetForCurrentThread() is not null)
        {
            return;
        }

        var options = new DispatcherQueueOptions
        {
            dwSize = Marshal.SizeOf<DispatcherQueueOptions>(),
            threadType = 2, // DQTYPE_THREAD_CURRENT
            apartmentType = 2 // DQTAT_COM_STA
        };

        var hr = CreateDispatcherQueueController(options, out _);
        Marshal.ThrowExceptionForHR(hr);

        var queue = DispatcherQueue.GetForCurrentThread();
        if (queue is not null)
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(queue));
        }
    }
}

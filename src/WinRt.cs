using System;
using System.Threading.Tasks;
using Windows.Foundation;

namespace QuickSnap
{
    /// <summary>
    /// Turns WinRT operations into Tasks. The usual AsTask() helpers need the Windows SDK's
    /// combined metadata at compile time; this keeps the project buildable without any SDK.
    /// </summary>
    static class WinRt
    {
        public static Task<T> Go<T>(this IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> t = new TaskCompletionSource<T>();
            op.Completed = delegate(IAsyncOperation<T> o, AsyncStatus s)
            {
                try
                {
                    if (s == AsyncStatus.Completed) t.TrySetResult(o.GetResults());
                    else if (s == AsyncStatus.Canceled) t.TrySetCanceled();
                    else t.TrySetException(o.ErrorCode);
                }
                catch (Exception ex) { t.TrySetException(ex); }
            };
            return t.Task;
        }
    }
}

using System;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The host's <see cref="MultiBrowserController"/> for the windows, set once by the host; null, or returning null = editor services not ready
    /// </summary>
    public static class MultiBrowserHost
    {
        public static Func<MultiBrowserController> Find;
    }
}

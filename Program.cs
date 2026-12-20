namespace spotifyAutoPause
{
    internal static class Program
    {
        internal const string ShowEventName = @"Local\spotifyAutoPause_show";

        [STAThread]
        static void Main()
        {
            using var mutex = new Mutex(true, @"Local\spotifyAutoPause_single_instance", out bool isNewInstance);

            if (!isNewInstance)
            {
                // Already running: ask the first copy to show its window, then quit
                try
                {
                    using var showEvent = EventWaitHandle.OpenExisting(ShowEventName);
                    showEvent.Set();
                }
                catch { /* first copy not ready yet, nothing to do */ }
                return;
            }

            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }
}
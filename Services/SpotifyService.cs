using System.Diagnostics;
using Windows.Media.Control;

namespace spotifyAutoPause.Services
{
    internal class SpotifyService
    {
        private bool pausedByProgram = false;

        public bool PausedByProgram => pausedByProgram;

        /// <param name="activity">process name -> is making sound (from AudioService)</param>
        /// <param name="watchedApps">apps the user switched ON in the UI</param>
        public async Task ManageSpotifyAsync(
            IReadOnlyDictionary<string, bool> activity,
            IReadOnlyCollection<string> watchedApps)
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

            // Find Spotify's media session (needed to send pause / play)
            GlobalSystemMediaTransportControlsSession? spotifySession = null;
            foreach (var session in manager.GetSessions())
            {
                string appId = session.SourceAppUserModelId ?? "";
                if (appId.Contains("Spotify", StringComparison.OrdinalIgnoreCase))
                {
                    spotifySession = session;
                    break;
                }
            }

            if (spotifySession == null)
            {
                pausedByProgram = false;
                return;
            }

            bool isSpotifyPlaying = activity.TryGetValue("spotify", out bool sp) && sp;

            // Only apps the user ticked can trigger a pause
            bool watchedAppPlaying = false;
            foreach (var app in watchedApps)
            {
                if (activity.TryGetValue(app, out bool playing) && playing)
                {
                    watchedAppPlaying = true;
                    break;
                }
            }

            if (watchedAppPlaying && isSpotifyPlaying)
            {
                Debug.WriteLine("Watched app is playing -> pausing Spotify.");
                await spotifySession.TryPauseAsync();
                pausedByProgram = true;
            }
            else if (!watchedAppPlaying && pausedByProgram && !isSpotifyPlaying)
            {
                Debug.WriteLine("Watched apps are quiet -> resuming Spotify.");
                await spotifySession.TryPlayAsync();
                pausedByProgram = false;
            }
        }
    }
}

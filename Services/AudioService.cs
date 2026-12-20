using NAudio.CoreAudioApi;
using System.Diagnostics;

namespace spotifyAutoPause.Services
{
    internal class AudioService
    {
        private const float PeakThreshold = 0.01f;

        /// <summary>
        /// One snapshot of every app that currently has an audio session.
        /// Key = process name, Value = true if it is actually making sound right now.
        /// (Browsers have many processes with the same name; they are merged with OR.)
        /// </summary>
        public Dictionary<string, bool> GetApplicationActivity()
        {
            var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

            var sessions = device.AudioSessionManager.Sessions;

            for (int i = 0; i < sessions.Count; i++)
            {
                try
                {
                    var session = sessions[i];
                    int processId = (int)session.GetProcessID;

                    if (processId == 0)
                        continue;   // system sounds

                    using var process = Process.GetProcessById(processId);
                    string name = process.ProcessName;

                    bool playing = session.AudioMeterInformation.MasterPeakValue > PeakThreshold;

                    result[name] = result.TryGetValue(name, out bool already)
                        ? already || playing
                        : playing;
                }
                catch
                {
                    // Ignore sessions that fail (process exited, access denied, ...)
                }
            }

            return result;
        }
    }
}
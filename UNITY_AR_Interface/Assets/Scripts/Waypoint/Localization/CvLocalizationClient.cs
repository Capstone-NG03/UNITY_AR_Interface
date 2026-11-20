using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.Networking;

namespace Waypoint.Localization
{
    /// <summary>
    /// Talks to cv-server/server.py over HTTP. A "Where am I?" request sends up to maxFramesPerRequest
    /// frames and only reports a confirmed place when the server answers OK with the same place on
    /// requiredAgreeingFrames frames in a row. Real-photo tests produced confident wrong answers, so a
    /// single OK result is not trusted.
    /// </summary>
    public class CvLocalizationClient : MonoBehaviour
    {
        public enum ServerState { Unknown, Checking, Reachable, Unreachable }

        const string UrlPrefsKey = "waypoint.cvServerUrl";
        const string TokenPrefsKey = "waypoint.cvServerToken";

        [Tooltip("Laptop running cv-server/server.py. 192.168.137.1 is the laptop's own address when the phone joins a Windows mobile hotspot.")]
        [SerializeField] string defaultServerUrl = "http://192.168.137.1:5000";
        [SerializeField] FrameSource cameraFrames;
        [SerializeField] FrameSource editorFrames;
        [Tooltip("In the Editor, send the test photos instead of the (simulated) camera.")]
        [SerializeField] bool useTestPhotosInEditor = true;
        [SerializeField] int timeoutSeconds = 6;
        [SerializeField] int maxFramesPerRequest = 4;
        [SerializeField] int requiredAgreeingFrames = 2;
        [SerializeField] float secondsBetweenFrames = 0.35f;

        public ServerState Server { get; private set; } = ServerState.Unknown;
        public string ServerMessage { get; private set; } = "Not checked yet";
        public string[] KnownPlaces { get; private set; } = Array.Empty<string>();
        public bool Busy { get; private set; }
        public LocalizationResult LastResult { get; private set; }
        public FixOutcome LastOutcome { get; private set; }

        /// <summary>Raised for every frame the server answers.</summary>
        public event Action<LocalizationResult> OnResult;

        /// <summary>Raised when a "Where am I?" request finishes, confirmed or not.</summary>
        public event Action<FixOutcome> OnFixFinished;

        string serverUrl;
        string token;

        public string ServerUrl
        {
            get => serverUrl;
            set
            {
                serverUrl = (value ?? "").Trim().TrimEnd('/');
                PlayerPrefs.SetString(UrlPrefsKey, serverUrl);
                PlayerPrefs.Save();
            }
        }

        public string Token
        {
            get => token;
            set
            {
                token = value ?? "";
                PlayerPrefs.SetString(TokenPrefsKey, token);
                PlayerPrefs.Save();
            }
        }

        public FrameSource ActiveFrames =>
            Application.isEditor && useTestPhotosInEditor && editorFrames ? editorFrames : cameraFrames;

        void Awake()
        {
            serverUrl = PlayerPrefs.GetString(UrlPrefsKey, defaultServerUrl);
            token = PlayerPrefs.GetString(TokenPrefsKey, "");
            if (!cameraFrames) cameraFrames = GetComponent<ArCameraFrameSource>();
            if (!editorFrames) editorFrames = GetComponent<FileFrameSource>();
        }

        void Start() => CheckServer();

        public void CheckServer()
        {
            if (Server != ServerState.Checking) StartCoroutine(Ping());
        }

        /// <summary>Starts a "Where am I?" request. Ignored while one is already running.</summary>
        public bool RequestFix()
        {
            if (Busy) return false;
            StartCoroutine(Fix());
            return true;
        }

        IEnumerator Ping()
        {
            Server = ServerState.Checking;
            ServerMessage = $"Checking {serverUrl} ...";
            using var req = UnityWebRequest.Get(serverUrl + "/ping");
            AddHeaders(req);
            req.timeout = timeoutSeconds;
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                var ping = JsonUtility.FromJson<PingResponse>(req.downloadHandler.text);
                KnownPlaces = ping?.places ?? Array.Empty<string>();
                Server = ServerState.Reachable;
                ServerMessage = $"Connected, {KnownPlaces.Length} places";
            }
            else
            {
                Server = ServerState.Unreachable;
                ServerMessage = req.responseCode == 401
                    ? "Server refused the token"
                    : $"Server unreachable ({req.error}). Same Wi-Fi? Firewall?";
            }
        }

        IEnumerator Fix()
        {
            Busy = true;
            var outcome = new FixOutcome();
            var frames = ActiveFrames;
            if (!frames)
            {
                outcome.Error = "No frame source configured";
                Finish(outcome);
                yield break;
            }

            frames.BeginRequest();
            string streakId = null;
            int streak = 0;

            for (int i = 0; i < maxFramesPerRequest; i++)
            {
                if (i > 0) yield return new WaitForSeconds(secondsBetweenFrames);

                if (!frames.TryCaptureJpeg(out byte[] jpeg, out string label, out string captureError))
                {
                    outcome.Error = captureError;
                    continue;
                }

                LocalizationResult result = null;
                string netError = null;
                yield return Send(jpeg, r => result = r, e => netError = e);
                outcome.FramesSent++;

                if (result == null)
                {
                    outcome.Error = netError;
                    if (Server == ServerState.Unreachable) break;   // no point retrying a dead connection
                    continue;
                }

                outcome.Error = null;
                result.frameLabel = label;
                LastResult = result;
                outcome.Last = result;
                OnResult?.Invoke(result);

                if (result.IsOk)
                {
                    streak = result.location_id == streakId ? streak + 1 : 1;
                    streakId = result.location_id;
                    if (streak >= requiredAgreeingFrames)
                    {
                        outcome.Confirmed = true;
                        outcome.LocationId = streakId;
                        break;
                    }
                }
                else
                {
                    streak = 0;
                    streakId = null;
                }
            }

            if (!outcome.Confirmed)
                outcome.LocationId = outcome.Last?.location_id ?? outcome.Last?.best_guess;
            Finish(outcome);
        }

        void Finish(FixOutcome outcome)
        {
            Busy = false;
            LastOutcome = outcome;
            OnFixFinished?.Invoke(outcome);
        }

        IEnumerator Send(byte[] jpeg, Action<LocalizationResult> onResult, Action<string> onError)
        {
            float start = Time.realtimeSinceStartup;
            using var req = new UnityWebRequest(serverUrl + "/localize", UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(jpeg) { contentType = "image/jpeg" },
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = timeoutSeconds
            };
            req.SetRequestHeader("Content-Type", "image/jpeg");
            double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            req.SetRequestHeader("X-Timestamp", now.ToString("F3", CultureInfo.InvariantCulture));
            AddHeaders(req);
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                if (req.result == UnityWebRequest.Result.ConnectionError)
                {
                    Server = ServerState.Unreachable;
                    ServerMessage = $"Lost connection ({req.error})";
                }
                onError($"{req.error} {req.downloadHandler?.text}".Trim());
                yield break;
            }

            Server = ServerState.Reachable;
            LocalizationResult result;
            try
            {
                result = JsonUtility.FromJson<LocalizationResult>(req.downloadHandler.text);
            }
            catch (Exception e)
            {
                onError("Bad response from server: " + e.Message);
                yield break;
            }
            result.roundTripMs = (Time.realtimeSinceStartup - start) * 1000f;
            onResult(result);
        }

        void AddHeaders(UnityWebRequest req)
        {
            if (!string.IsNullOrEmpty(token)) req.SetRequestHeader("X-Token", token);
        }
    }
}

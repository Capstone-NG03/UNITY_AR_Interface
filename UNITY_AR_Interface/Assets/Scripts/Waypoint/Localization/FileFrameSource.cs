using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Waypoint.Localization
{
    /// <summary>
    /// Sends saved photos instead of the camera, for testing in the Editor or XR Simulation.
    /// Each "Where am I?" request moves to the next photo and sends that same photo for every frame of the
    /// request, so the "same place twice in a row" rule can be met. The default folder is the repository's
    /// cv-server/data/test/real_viewpoint, where each photo sits in a folder named after its true place.
    /// </summary>
    public class FileFrameSource : FrameSource
    {
        [Tooltip("Folder of test photos. Relative paths are resolved from the Unity project folder.")]
        [SerializeField] string folder = "../cv-server/data/test/real_viewpoint";

        string[] files = Array.Empty<string>();
        int index = -1;

        public string CurrentFile => index >= 0 && index < files.Length ? files[index] : null;

        /// <summary>The folder name of the current photo, which is the place it really shows.</summary>
        public string CurrentTruth => CurrentFile == null ? null : Path.GetFileName(Path.GetDirectoryName(CurrentFile));

        public override string Describe => files.Length == 0
            ? $"test photos (none found in {ResolvedFolder})"
            : $"test photo {index + 1}/{files.Length}";

        string ResolvedFolder => Path.IsPathRooted(folder)
            ? folder
            : Path.GetFullPath(Path.Combine(Application.dataPath, "..", folder));

        void Awake() => Reload();

        public void Reload()
        {
            string dir = ResolvedFolder;
            if (!Directory.Exists(dir))
            {
                string streaming = Path.Combine(Application.streamingAssetsPath, "TestFrames");
                dir = Directory.Exists(streaming) ? streaming : null;
            }
            files = dir == null
                ? Array.Empty<string>()
                : Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.Ordinal)
                    .ToArray();
            index = -1;
        }

        public override void BeginRequest()
        {
            if (files.Length > 0) index = (index + 1) % files.Length;
        }

        public override bool TryCaptureJpeg(out byte[] jpeg, out string label, out string error)
        {
            jpeg = null;
            label = null;
            error = null;
            if (CurrentFile == null)
            {
                error = $"No test photos found in {ResolvedFolder}";
                return false;
            }
            jpeg = File.ReadAllBytes(CurrentFile);
            label = $"{CurrentTruth}/{Path.GetFileName(CurrentFile)}";
            return true;
        }
    }
}

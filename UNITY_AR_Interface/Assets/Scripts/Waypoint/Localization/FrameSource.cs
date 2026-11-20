using UnityEngine;

namespace Waypoint.Localization
{
    /// <summary>Somewhere to get a JPEG frame for the CV server: the AR camera, or test photos in the Editor.</summary>
    public abstract class FrameSource : MonoBehaviour
    {
        /// <summary>Called once at the start of each "Where am I?" request, before any frames are captured.</summary>
        public virtual void BeginRequest() { }

        /// <summary>Captures one frame as JPEG bytes. Returns false with a reason if no frame is available.</summary>
        public abstract bool TryCaptureJpeg(out byte[] jpeg, out string label, out string error);

        public abstract string Describe { get; }
    }
}

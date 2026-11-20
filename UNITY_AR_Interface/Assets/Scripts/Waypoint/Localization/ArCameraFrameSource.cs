using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Waypoint.Localization
{
    /// <summary>
    /// Grabs the latest AR camera image on the CPU, downsizes it, turns it upright for the current
    /// screen orientation and encodes it as JPEG. The CV server shrinks images to 512 px anyway,
    /// so sending ~640 px keeps uploads around 50-100 KB.
    /// </summary>
    public class ArCameraFrameSource : FrameSource
    {
        [SerializeField] ARCameraManager cameraManager;
        [SerializeField] int maxSide = 640;
        [SerializeField, Range(30, 95)] int jpegQuality = 80;
        [Tooltip("Extra clockwise quarter turns, if photos arrive sideways on a particular phone.")]
        [SerializeField, Range(0, 3)] int extraQuarterTurns = 0;

        Texture2D texture;
        int frameCount;

        public override string Describe => "AR camera";

        void Awake()
        {
            if (!cameraManager) cameraManager = FindAnyObjectByType<ARCameraManager>();
        }

        public override bool TryCaptureJpeg(out byte[] jpeg, out string label, out string error)
        {
            jpeg = null;
            label = null;
            error = null;
            if (!cameraManager)
            {
                error = "No ARCameraManager in the scene";
                return false;
            }
            if (!cameraManager.TryAcquireLatestCpuImage(out XRCpuImage image))
            {
                error = "Camera image not available yet";
                return false;
            }

            using (image)
            {
                // Downsample by a power of two until the longest side fits maxSide.
                int factor = 1;
                while (Mathf.Max(image.width, image.height) / factor > maxSide) factor *= 2;
                int w = image.width / factor, h = image.height / factor;

                var conversion = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, XRCpuImage.Transformation.None)
                {
                    outputDimensions = new Vector2Int(w, h)
                };
                using var raw = new NativeArray<byte>(image.GetConvertedDataSize(conversion), Allocator.Temp);
                image.Convert(conversion, raw);

                int turns = (QuarterTurnsForScreen() + extraQuarterTurns) % 4;
                var pixels = RotateToTexture(raw, w, h, turns, out int ow, out int oh);

                if (!texture || texture.width != ow || texture.height != oh)
                {
                    if (texture) Destroy(texture);
                    texture = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
                }
                texture.SetPixels32(pixels);
                jpeg = texture.EncodeToJPG(jpegQuality);
            }

            label = $"camera #{++frameCount}";
            return true;
        }

        // The phone camera sensor is mounted landscape. Portrait needs one clockwise quarter turn.
        static int QuarterTurnsForScreen()
        {
            switch (Screen.orientation)
            {
                case ScreenOrientation.Portrait: return 1;
                case ScreenOrientation.LandscapeRight: return 2;
                case ScreenOrientation.PortraitUpsideDown: return 3;
                default: return 0;   // LandscapeLeft matches the sensor
            }
        }

        /// <summary>
        /// Rotates a top-left-origin RGBA image clockwise by <paramref name="turns"/> quarter turns and
        /// returns it bottom-row-first, which is the row order Texture2D expects.
        /// </summary>
        public static Color32[] RotateToTexture(NativeArray<byte> rgba, int w, int h, int turns, out int ow, out int oh)
        {
            bool swap = turns % 2 == 1;
            ow = swap ? h : w;
            oh = swap ? w : h;
            var dst = new Color32[ow * oh];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int rx, ry;
                    switch (turns)
                    {
                        case 1: rx = h - 1 - y; ry = x; break;
                        case 2: rx = w - 1 - x; ry = h - 1 - y; break;
                        case 3: rx = y; ry = w - 1 - x; break;
                        default: rx = x; ry = y; break;
                    }
                    int s = (y * w + x) * 4;
                    dst[(oh - 1 - ry) * ow + rx] = new Color32(rgba[s], rgba[s + 1], rgba[s + 2], 255);
                }
            }
            return dst;
        }

        void OnDestroy()
        {
            if (texture) Destroy(texture);
        }
    }
}

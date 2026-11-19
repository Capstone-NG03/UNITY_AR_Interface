// A 3D navigation arrow built from primitives (no prefab or material asset needed).
// It points along its local forward axis (+Z). Turning is a rotation around the local up axis (+Y):
// in Unity, +90 degrees about Y turns forward to the right when seen from above.
using UnityEngine;

namespace Waypoint
{
    public class NavArrow : MonoBehaviour
    {
        public static readonly Color Green = new(0.46f, 1f, 0.75f);   // the web prototype's #75FFBE

        [Tooltip("How fast the arrow turns to a new direction, in degrees per second.")]
        public float turnSpeed = 270f;

        Transform arrowShape, arrivalDisc;
        Quaternion targetRotation = Quaternion.identity;

        // Adds a NavArrow to a new child object of `parent`, so it moves and turns with the parent.
        public static NavArrow Create(Transform parent, float length = 0.5f)
        {
            var go = new GameObject("NavArrow");
            go.transform.SetParent(parent, false);
            var arrow = go.AddComponent<NavArrow>();
            arrow.Build(length);
            return arrow;
        }

        void Build(float length)
        {
            arrowShape = new GameObject("Arrow shape").transform;
            arrowShape.SetParent(transform, false);
            float w = length * 0.16f, h = length * 0.04f;
            // Shaft along -Z..+Z, head at the +Z end: a square turned 45 degrees reads as an arrow tip.
            Part(arrowShape, new Vector3(0, h / 2, -length * 0.1f), new Vector3(w, h, length * 0.7f), 0);
            Part(arrowShape, new Vector3(0, h / 2, length * 0.34f), new Vector3(length * 0.4f, h, length * 0.4f), 45);

            arrivalDisc = Part(transform, new Vector3(0, 0.005f, 0), new Vector3(length, 0.005f, length), 0, PrimitiveType.Cylinder);
            arrivalDisc.gameObject.SetActive(false);
        }

        static Transform Part(Transform parent, Vector3 localPos, Vector3 scale, float yaw, PrimitiveType type = PrimitiveType.Cube)
        {
            var p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(parent, false);
            p.transform.localPosition = localPos;
            p.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            p.transform.localScale = scale;
            p.GetComponent<Renderer>().material.color = Green;
            return p.transform;
        }

        // Point the arrow for a maneuver. Angles are relative to the parent's forward direction,
        // just as the web prototype's arrow turned relative to the marker's top edge.
        public void Show(Maneuver maneuver)
        {
            bool arrived = maneuver == Maneuver.Arrive;
            arrowShape.gameObject.SetActive(!arrived);
            arrivalDisc.gameObject.SetActive(arrived);
            float yaw = maneuver switch { Maneuver.Left => -90f, Maneuver.Right => 90f, _ => 0f };
            targetRotation = Quaternion.Euler(0, yaw, 0);
        }

        void Update()
        {
            // Smoothly turn toward the target (local rotation = relative to the parent).
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, targetRotation, turnSpeed * Time.deltaTime);
        }
    }
}

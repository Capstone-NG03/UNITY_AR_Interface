// Copied from Capstone-NG03/IndoorNavSensorTest, Assets/MotionSensorProvider.cs (commit 6913061).
// Changes for the AR demo (see unity/WaypointAR/PROVENANCE.md):
//   - CSV recording is off by default (autoRecord); SessionLogger records the merged log instead.
//   - Added TiltCompensatedHeading: works with the phone held upright for AR, not just flat.
//   - Removed the legacy Input.compass call (this project uses the Input System only, so it threw).
// Movement and turning interpretation are unchanged.
using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

public class MotionSensorProvider : MonoBehaviour
{
    [Header("Sampling")]
    public bool autoRecord = false;
    public float csvInterval = 0.5f;

    [Header("Movement tuning")]
    public float movementThreshold = 0.12f;
    public float movementSmoothing = 0.20f;
    public float movementHoldTime = 1.0f;

    [Header("Turning tuning")]
    public float turnThreshold = 0.12f;
    public float turnReturnDelay = 0.7f;

    [Header("Heading")]
    [Tooltip("Unity reports gravity pointing towards the ground (flat, face up = (0,0,-1)). " +
             "If the tilt-compensated heading comes out mirrored (east and west swapped) on a device, untick this.")]
    public bool gravityPointsDown = true;
    [Tooltip("Added to the magnetic heading. Leave at 0 while the route graph's bearings are measured " +
             "with this same compass (magnetic). Set to the local declination (about -10 for Ontario) only " +
             "if bearings come from a true-north floor plan.")]
    public float declinationDeg = 0f;
    [Tooltip("Smoothing for the tilt-compensated heading, 0 = none, closer to 1 = smoother.")]
    [Range(0f, 0.95f)] public float headingSmoothing = 0.8f;

    // Sensor devices
    private Accelerometer accelerometer;
    private UnityEngine.InputSystem.Gyroscope gyroscope;
    private GravitySensor gravitySensor;
    private LinearAccelerationSensor linearAccelerationSensor;
    private AttitudeSensor attitudeSensor;
    private MagneticFieldSensor magneticFieldSensor;
    private PressureSensor pressureSensor;

    // Raw sensor readings
    public Vector3 Acceleration { get; private set; }
    public Vector3 AngularVelocity { get; private set; }
    public Vector3 Gravity { get; private set; }
    public Vector3 LinearAcceleration { get; private set; }
    public Vector3 MagneticField { get; private set; }
    public Quaternion DeviceAttitude { get; private set; }
    public float Pressure { get; private set; } = -1f;

    // Availability
    public bool HasAccelerometer => accelerometer != null;
    public bool HasGyroscope => gyroscope != null;
    public bool HasGravity => gravitySensor != null;
    public bool HasLinearAcceleration =>
        linearAccelerationSensor != null;
    public bool HasAttitude => attitudeSensor != null;
    public bool HasMagnetometer => magneticFieldSensor != null;
    public bool HasPressure => pressureSensor != null;

    // Interpreted values
    // Flat-phone heading from the original sensor test (kept for comparison in the log).
    public float HeadingDegrees { get; private set; } = -1f;
    public string CompassDirection { get; private set; } = "UNAVAILABLE";

    // Heading of the direction the back camera points (or the top edge when the phone is flat),
    // 0-360 clockwise from magnetic north, or -1 when unavailable.
    public float TiltCompensatedHeading { get; private set; } = -1f;
    public string TiltCompassDirection { get; private set; } = "UNAVAILABLE";

    public string TurnDirection { get; private set; } = "STRAIGHT";
    public string MovementStatus { get; private set; } = "STATIONARY";
    public string MotionInterpretation { get; private set; } =
        "STATIONARY";

    public float RotationRate { get; private set; }
    public float MovementMagnitude { get; private set; }
    public float SmoothedMovement { get; private set; }

    // Recording information
    public bool IsRecording => writer != null;
    public int SampleCount { get; private set; }
    public string CurrentFilePath => currentFilePath;

    private StreamWriter writer;
    private string currentFilePath;

    private float elapsedTime;
    private float csvTimer;
    private float lastMovementTime;
    private float lastTurnTime;
    private Vector2 headingVector;   // smoothed (sin, cos) of the tilt-compensated heading

    private void Start()
    {
        InitializeSensors();
        if (autoRecord)
            StartRecording();
    }

    private void InitializeSensors()
    {
        accelerometer = Accelerometer.current;
        gyroscope = UnityEngine.InputSystem.Gyroscope.current;
        gravitySensor = GravitySensor.current;
        linearAccelerationSensor = LinearAccelerationSensor.current;
        attitudeSensor = AttitudeSensor.current;
        magneticFieldSensor = MagneticFieldSensor.current;
        pressureSensor = PressureSensor.current;

        if (accelerometer != null)
            InputSystem.EnableDevice(accelerometer);

        if (gyroscope != null)
            InputSystem.EnableDevice(gyroscope);

        if (gravitySensor != null)
            InputSystem.EnableDevice(gravitySensor);

        if (linearAccelerationSensor != null)
            InputSystem.EnableDevice(linearAccelerationSensor);

        if (attitudeSensor != null)
            InputSystem.EnableDevice(attitudeSensor);

        if (magneticFieldSensor != null)
            InputSystem.EnableDevice(magneticFieldSensor);

        if (pressureSensor != null)
            InputSystem.EnableDevice(pressureSensor);

        Debug.Log("MotionSensorProvider initialized.");
        Debug.Log("Accelerometer: " + HasAccelerometer);
        Debug.Log("Gyroscope: " + HasGyroscope);
        Debug.Log("Gravity: " + HasGravity);
        Debug.Log("Linear acceleration: " + HasLinearAcceleration);
        Debug.Log("Attitude: " + HasAttitude);
        Debug.Log("Magnetometer: " + HasMagnetometer);
        Debug.Log("Pressure: " + HasPressure);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        elapsedTime += dt;

        // Read sensors every frame so short rotations are less likely
        // to be missed.
        ReadSensors();
        InterpretMovement();
        InterpretTurning();
        UpdateMotionInterpretation();

        // Save CSV less frequently to reduce file-writing overhead.
        csvTimer += dt;

        if (csvTimer >= csvInterval)
        {
            csvTimer = 0f;
            WriteCSVRow();
        }
    }

    private void ReadSensors()
    {
        if (accelerometer != null)
            Acceleration = accelerometer.acceleration.ReadValue();

        if (gyroscope != null)
            AngularVelocity = gyroscope.angularVelocity.ReadValue();

        if (gravitySensor != null)
            Gravity = gravitySensor.gravity.ReadValue();

        if (linearAccelerationSensor != null)
            LinearAcceleration =
                linearAccelerationSensor.acceleration.ReadValue();

        if (attitudeSensor != null)
            DeviceAttitude = attitudeSensor.attitude.ReadValue();

        if (magneticFieldSensor != null)
            MagneticField = magneticFieldSensor.magneticField.ReadValue();

        if (pressureSensor != null)
            Pressure = pressureSensor.atmosphericPressure.ReadValue();

        CalculateHeading();
        CalculateTiltCompensatedHeading();
    }

    // Calibrated for the user's measured FLAT-phone readings.
    // Not yet a camera-aligned or tilt-compensated AR heading.
    private void CalculateHeading()
    {
        HeadingDegrees = -1f;
        CompassDirection = "UNAVAILABLE";

        if (magneticFieldSensor == null)
            return;

        float x = MagneticField.x;
        float y = MagneticField.y;

        if (float.IsNaN(x) || float.IsNaN(y) ||
            float.IsInfinity(x) || float.IsInfinity(y))
            return;

        if (Mathf.Abs(x) < 0.01f && Mathf.Abs(y) < 0.01f)
            return;

        float angle = Mathf.Atan2(-x, y) * Mathf.Rad2Deg;

        HeadingDegrees = (angle + 360f) % 360f;
        CompassDirection = GetCompassDirection(HeadingDegrees);
    }

    // Heading that works while the phone is held upright for AR. Uses gravity to find the horizontal
    // plane, so it does not depend on how the phone is tilted. The app is locked to portrait, so the
    // gravity and magnetometer readings share the phone's own axes.
    private void CalculateTiltCompensatedHeading()
    {
        TiltCompensatedHeading = -1f;
        TiltCompassDirection = "UNAVAILABLE";

        if (magneticFieldSensor == null)
            return;

        Vector3 g = HasGravity ? Gravity : Acceleration;
        if (g.sqrMagnitude < 1e-4f)
            return;

        Vector3 down = gravityPointsDown ? g : -g;
        float raw = ComputeTiltCompensatedHeading(down, MagneticField);
        if (raw < 0f)
            return;

        // Smooth on the circle so 359 -> 1 does not swing through 180.
        float rad = (raw + declinationDeg) * Mathf.Deg2Rad;
        var v = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
        headingVector = headingVector == Vector2.zero ? v : Vector2.Lerp(v, headingVector, headingSmoothing);
        float smoothed = Mathf.Atan2(headingVector.x, headingVector.y) * Mathf.Rad2Deg;

        TiltCompensatedHeading = (smoothed + 360f) % 360f;
        TiltCompassDirection = GetCompassDirection(TiltCompensatedHeading);
    }

    /// <summary>
    /// Magnetic heading (0-360, clockwise from north) of the phone's back-camera axis (device -Z),
    /// or of its top edge (device +Y) when the camera points almost straight up or down.
    /// <paramref name="down"/> is gravity pointing towards the ground and <paramref name="magneticField"/>
    /// the magnetometer reading, both in device axes (x right, y top edge, z out of the screen).
    /// Returns -1 if the inputs are degenerate.
    /// </summary>
    public static float ComputeTiltCompensatedHeading(Vector3 down, Vector3 magneticField)
    {
        if (down.sqrMagnitude < 1e-6f || magneticField.sqrMagnitude < 1e-6f)
            return -1f;

        down.Normalize();
        Vector3 east = Vector3.Cross(down, magneticField);
        if (east.sqrMagnitude < 1e-6f)
            return -1f;   // field parallel to gravity (magnetic pole, or a bad reading)
        east.Normalize();
        Vector3 north = Vector3.Cross(-down, east);

        Vector3 pointing = new Vector3(0f, 0f, -1f);              // back camera
        if (Mathf.Abs(Vector3.Dot(pointing, down)) > 0.9f)
            pointing = new Vector3(0f, 1f, 0f);                   // phone flat: use the top edge

        float angle = Mathf.Atan2(Vector3.Dot(pointing, east), Vector3.Dot(pointing, north)) * Mathf.Rad2Deg;
        return (angle + 360f) % 360f;
    }

    private string GetCompassDirection(float degrees)
    {
        string[] directions =
        {
            "N", "NE", "E", "SE",
            "S", "SW", "W", "NW"
        };

        int index = Mathf.RoundToInt(degrees / 45f) % 8;
        return directions[index];
    }

    private void InterpretMovement()
    {
        if (linearAccelerationSensor == null)
        {
            MovementStatus = "UNAVAILABLE";
            return;
        }

        MovementMagnitude = LinearAcceleration.magnitude;

        SmoothedMovement = Mathf.Lerp(
            SmoothedMovement,
            MovementMagnitude,
            movementSmoothing
        );

        if (SmoothedMovement > movementThreshold)
        {
            lastMovementTime = elapsedTime;
            MovementStatus = "MOVING";
        }
        else if (elapsedTime - lastMovementTime > movementHoldTime)
        {
            MovementStatus = "STATIONARY";
        }
    }

    private void InterpretTurning()
    {
        if (gyroscope == null)
        {
            TurnDirection = "UNAVAILABLE";
            RotationRate = 0f;
            return;
        }

        // Preserves the original sign convention from the initial test.
        // This assumes the same phone orientation used during calibration.
        RotationRate = AngularVelocity.z;

        if (RotationRate > turnThreshold)
        {
            TurnDirection = "LEFT";
            lastTurnTime = elapsedTime;
        }
        else if (RotationRate < -turnThreshold)
        {
            TurnDirection = "RIGHT";
            lastTurnTime = elapsedTime;
        }
        else if (elapsedTime - lastTurnTime > turnReturnDelay)
        {
            TurnDirection = "STRAIGHT";
        }
    }

    private void UpdateMotionInterpretation()
    {
        if (MovementStatus == "UNAVAILABLE" ||
            TurnDirection == "UNAVAILABLE")
        {
            MotionInterpretation = "SENSOR DATA UNAVAILABLE";
            return;
        }

        if (MovementStatus == "STATIONARY")
        {
            MotionInterpretation = "STATIONARY";
        }
        else if (TurnDirection == "LEFT")
        {
            MotionInterpretation = "MOVING - TURNING LEFT";
        }
        else if (TurnDirection == "RIGHT")
        {
            MotionInterpretation = "MOVING - TURNING RIGHT";
        }
        else if (TurnDirection == "STRAIGHT")
        {
            MotionInterpretation = "WALKING STRAIGHT (ESTIMATE)";
        }
        else
        {
            MotionInterpretation = "MOVING - DIRECTION UNCERTAIN";
        }
    }

    public void StartRecording()
    {
        if (writer != null)
            return;

        SampleCount = 0;

        string filename =
            "motion_log_" +
            DateTime.Now.ToString("yyyyMMdd_HHmmss") +
            ".csv";

        currentFilePath = Path.Combine(
            Application.persistentDataPath,
            filename
        );

        try
        {
            writer = new StreamWriter(currentFilePath, false);

            writer.WriteLine(
                "Sample,TimestampUTC,ElapsedSeconds," +
                "AccelX,AccelY,AccelZ," +
                "GyroX,GyroY,GyroZ," +
                "GravityX,GravityY,GravityZ," +
                "LinearAccelX,LinearAccelY,LinearAccelZ," +
                "AttitudeX,AttitudeY,AttitudeZ,AttitudeW," +
                "MagneticX,MagneticY,MagneticZ," +
                "Pressure,HeadingDegrees,CompassDirection," +
                "TurnDirection,MovementStatus,MotionInterpretation," +
                "RotationRate,MovementMagnitude,SmoothedMovement," +
                "TiltCompensatedHeading"
            );

            writer.Flush();
            Debug.Log("Recording: " + currentFilePath);
        }
        catch (Exception e)
        {
            Debug.LogError("CSV recording failed: " + e.Message);
            writer = null;
        }
    }

    private void WriteCSVRow()
    {
        if (writer == null)
            return;

        SampleCount++;

        string timestamp = DateTime.UtcNow.ToString(
            "yyyy-MM-dd HH:mm:ss.fff",
            CultureInfo.InvariantCulture
        );

        string[] values =
        {
            SampleCount.ToString(),
            timestamp,
            F(elapsedTime),

            F(Acceleration.x), F(Acceleration.y), F(Acceleration.z),
            F(AngularVelocity.x), F(AngularVelocity.y), F(AngularVelocity.z),
            F(Gravity.x), F(Gravity.y), F(Gravity.z),
            F(LinearAcceleration.x), F(LinearAcceleration.y),
            F(LinearAcceleration.z),

            F(DeviceAttitude.x), F(DeviceAttitude.y),
            F(DeviceAttitude.z), F(DeviceAttitude.w),

            F(MagneticField.x), F(MagneticField.y), F(MagneticField.z),

            F(Pressure),
            F(HeadingDegrees),
            CompassDirection,
            TurnDirection,
            MovementStatus,
            MotionInterpretation,
            F(RotationRate),
            F(MovementMagnitude),
            F(SmoothedMovement),
            F(TiltCompensatedHeading)
        };

        writer.WriteLine(string.Join(",", values));
        writer.Flush();
    }

    private string F(float value)
    {
        return value.ToString("F4", CultureInfo.InvariantCulture);
    }

    public void StopRecording()
    {
        if (writer == null)
            return;

        writer.Flush();
        writer.Close();
        writer = null;

        Debug.Log("CSV saved: " + currentFilePath);
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused && writer != null)
            writer.Flush();
    }

    private void OnApplicationQuit()
    {
        StopRecording();
    }

    private void OnDestroy()
    {
        StopRecording();
    }
}

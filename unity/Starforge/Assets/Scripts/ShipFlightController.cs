using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Arcade flight through the canyon: WASD thrust, mouse steers heading.
/// </summary>
public class ShipFlightController : MonoBehaviour
{
    [Header("Movement")]
    public float thrustSpeed = 28f;
    public float strafeSpeed = 18f;
    public float liftSpeed = 14f;
    public float idleDrift = 10f;

    [Header("Mouse steering")]
    public float mouseSensitivity = 0.12f;
    public float pitchLimit = 28f;

    /// <summary>Reach of the ship from its pivot in any heading, so a yawed nose or wing also clears the rock.</summary>
    const float ShipRadius = 4.4f;

    /// <summary>How far the pivot may move from the lane center line, measured across the lane.</summary>
    public const float LaneClamp = CanyonPath.FloorHalfWidth - ShipRadius;

    float _yaw;
    float _pitch;

    void Start()
    {
        var euler = transform.rotation.eulerAngles;
        _yaw = euler.y;
        _pitch = euler.x;
        if (_pitch > 180f)
            _pitch -= 360f;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        var mouse = Mouse.current;
        if (mouse != null)
        {
            var delta = mouse.delta.ReadValue();
            _yaw += delta.x * mouseSensitivity;
            _pitch -= delta.y * mouseSensitivity;
            _pitch = Mathf.Clamp(_pitch, -pitchLimit, pitchLimit);
        }

        transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);

        var localMove = Vector3.zero;
        if (keyboard.wKey.isPressed)
            localMove += Vector3.forward;
        if (keyboard.sKey.isPressed)
            localMove -= Vector3.forward;
        if (keyboard.aKey.isPressed)
            localMove -= Vector3.right;
        if (keyboard.dKey.isPressed)
            localMove += Vector3.right;
        if (keyboard.spaceKey.isPressed)
            localMove += Vector3.up;
        if (keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed)
            localMove -= Vector3.up;

        Vector3 velocity;
        if (localMove.sqrMagnitude > 0.01f)
        {
            localMove.Normalize();
            velocity = transform.TransformDirection(new Vector3(
                localMove.x * strafeSpeed,
                localMove.y * liftSpeed + (localMove.z > 0 ? 0f : 0f),
                localMove.z * thrustSpeed));
        }
        else
        {
            velocity = transform.forward * idleDrift;
        }

        transform.position += velocity * Time.deltaTime;

        var p = transform.position;
        p.y = Mathf.Clamp(p.y, 5f, 24f);
        p.z = Mathf.Clamp(p.z, CanyonPath.FlightMinZ, CanyonPath.FlightMaxZ);
        var center = CanyonPath.CenterX(p.z);
        var reach = CanyonPath.AcrossToX(LaneClamp, p.z);
        p.x = Mathf.Clamp(p.x, center - reach, center + reach);
        transform.position = p;
    }

    void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
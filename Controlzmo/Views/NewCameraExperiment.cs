using Controlzmo.GameControllers;
using Controlzmo.Hubs;
using Lombok.NET;
using Microsoft.AspNetCore.SignalR;
using Microsoft.FlightSimulator.SimConnect;
using SimConnectzmo;
using System;

//https://docs.flightsimulator.com/msfs2024/retail/programming-apis/simconnect/api-reference/camera/camera-api/
//https://devsupport.flightsimulator.com/t/camera-api-discussion/17193
namespace Controlzmo.Views
{
    [Component, RequiredArgsConstructor]
    public partial class CamerazmoStatus : IOnSimConnect
    {
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;

        private bool _isAcquired;
        public bool IsAcquired { get => _isAcquired; }

        private SIMCONNECT_DATA_CAMERA _currentData;
        public SIMCONNECT_DATA_CAMERA CurrentData { get => _currentData; }

        public void OnConnected(ExtendedSimConnect simConnect)
        {
            _isAcquired = false;
            simConnect.OnRecvCameraStatus += ReceiveCameraStatus;
            simConnect.SubscribeToCameraStatusUpdate();
            simConnect.OnRecvCameraData += ReceiveCameraData;
        }

        private void ReceiveCameraStatus(SimConnect simConnect, SIMCONNECT_RECV_CAMERA_STATUS data)
        {
            bool _newState = data.acquiredState == 1 && data.bGameControlled == 0;
            if (_newState != _isAcquired) {
                _isAcquired = _newState;
                RefreshCameraData(simConnect);
Console.Error.WriteLine($"Camera API Status: is it? {_isAcquired} - raw data: acqSt {data.acquiredState} gameCont? {data.bGameControlled} dwId {data.dwID} version {data.dwVersion}");
            }
        }

        internal void RefreshCameraData(SimConnect simConnect) => simConnect.CameraGet((uint) SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT);

        private void ReceiveCameraData(SimConnect sender, SIMCONNECT_RECV_CAMERA_DATA data) => LogAndStoreData(data.CameraData);

        private void LogAndStoreData(SIMCONNECT_DATA_CAMERA newData)
        {
            _currentData = newData;
            hub.Clients.All.SetFromSim("camera", String.Join("\n", [
                $"posRef={_currentData.PositionReferential} on {_currentData.PositionReferentialObjectId}; FOV={_currentData.Fov:F2}",
                $"right={_currentData.Position.x:F3}m up={_currentData.Position.y:F3}m fore={_currentData.Position.z:F3}m",
                $"rotRef={_currentData.RotationReferential} on {_currentData.RotationReferentialObjectId}",
                $"pitchDown={_currentData.Pbh.Pitch:F3}, yawRight={_currentData.Pbh.Bank:F3}, rollLeft={_currentData.Pbh.Heading:F3}",
                // Rarely used?
                $"tRight={_currentData.TargetedPos.x:F2}m, tUp={_currentData.TargetedPos.y:F2}m tFore={_currentData.TargetedPos.z:F2}m",
            ]));
        }

        internal void SetData(SimConnect simConnect, SIMCONNECT_DATA_CAMERA newData, uint mask)
        {
            LogAndStoreData(newData);
            simConnect.CameraSet(newData, mask);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class ExperimentalCameraToggle : AbstractButtonShortLongPress<TmFerrariGamepad>, IOnSimConnect
    {
        private readonly CamerazmoStatus status;

        public void OnConnected(ExtendedSimConnect simConnect) => simConnect.OnRecvCameraDefinitionList += ReceiveCameraDefinitions;
        public override int GetButton() => TmFerrariGamepad.BUTTON_LEFT_STICK;
        // This locks out all other camera control by default.
        public override void OnLongPress(ExtendedSimConnect simConnect) => simConnect.EnumerateCameraDefinitions();

        public override void OnShortPress(ExtendedSimConnect simConnect)
        {
            if (status.IsAcquired)
                simConnect.CameraRelease(null);
            else
                // Despite the docs claiming that this is an exclusive lock, quick view "keys" still change the view!
                simConnect.CameraAcquire("Controlzmo");
        }

        private void ReceiveCameraDefinitions(SimConnect sc, SIMCONNECT_RECV_CAMERA_DEFINITION_LIST data)
        {
Console.Error.WriteLine($"What do we do with camera defintions? {data.dwEntryNumber + 1} of {data.dwOutOf}, size {data.dwSize} with {data.dwArraySize}");
            for (int i = 0; i < data.dwArraySize; ++i) {
                Console.Error.WriteLine($"\t[{data.dwEntryNumber}/{i}] {((SIMCONNECT_CAMERA_DEFINITION_ITEM)data.rgData[i]).Str}");
            }
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class ApplyCameraControlInputs
    {
/*MSFS uses a left-handed coordinate system:
• +X: Right
• +Y: Up
• +Z: Forward
• Rotations (PBH): Pitch (theta, nose down is positive), Bank/Roll (phi, right wing down is positive), Heading/Yaw (psi, clockwise/right is positive), in radians (or degrees depending on the specific SDK struct—verify against your SDK header).
To avoid gimbal lock during full 6-DOF flight (including loops and barrel rolls), store your camera's orientation as a System.Numerics.Quaternion, integrate local angular velocities into it, and only convert to PBH at the very end when sending data to SimConnect.

6-DOF Integration Algorithm

csharp
using System;
using System.Numerics;

public class Camera6DofController
{
    // Position in meters (relative to Aircraft Datum or local tangent plane)
    public Vector3 Position { get; set; } = new Vector3(0, 1.5f, -10f);
    
    // Orientation stored as a Quaternion to allow unrestricted 6-DOF rotation
    public Quaternion Orientation { get; set; } = Quaternion.Identity;
    
    public float Fov { get; set; } = 0.8f; // Radians (~45 deg)

    /// <summary>
    /// Updates camera position and rotation relative to its current view direction.
    /// </summary>
    /// <param name="localMove">X = Strafe Right/Left, Y = Heave Up/Down, Z = Surge Forward/Back (-1 to 1)</param>
    /// <param name="localRotate">X = Pitch, Y = Yaw, Z = Roll (-1 to 1)</param>
    /// <param name="moveSpeed">Meters per second</param>
    /// <param name="rotSpeed">Radians per second</param>
    /// <param name="dt">Delta time in seconds</param>
    public void Update(Vector3 localMove, Vector3 localRotate, float moveSpeed, float rotSpeed, float dt)
    {
        // 1. Apply local rotations (Pitch around local X, Yaw around local Y, Roll around local Z)
        // Order: Yaw -> Pitch -> Roll for natural flight feel
        Quaternion qYaw   = Quaternion.CreateFromAxisAngle(Vector3.UnitY, localRotate.Y * rotSpeed * dt);
        Quaternion qPitch = Quaternion.CreateFromAxisAngle(Vector3.UnitX, localRotate.X * rotSpeed * dt);
        Quaternion qRoll  = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, localRotate.Z * rotSpeed * dt);

        // Post-multiply to rotate around the camera's OWN local axes
        Orientation = Quaternion.Normalize(Orientation * qYaw * qPitch * qRoll);

        // 2. Transform local movement vector into the parent coordinate frame
        if (localMove.LengthSquared() > 0.0001f)
        {
            if (localMove.LengthSquared() > 1f)
                localMove = Vector3.Normalize(localMove);

            // Rotates local (Right, Up, Forward) by camera orientation
            Vector3 worldDelta = Vector3.Transform(localMove, Orientation);
            Position += worldDelta * moveSpeed * dt;
        }
    }

    /// <summary>
    /// Extracts Pitch, Bank, and Heading (in radians) from the Quaternion for SimConnect.
    /// </summary>
    public Vector3 GetPbhRadians()
    {
        // Extract forward and up vectors in MSFS left-handed space (+X Right, +Y Up, +Z Forward)
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, Orientation);
        Vector3 up      = Vector3.Transform(Vector3.UnitY, Orientation);
        Vector3 right   = Vector3.Transform(Vector3.UnitX, Orientation);

        // Heading (Yaw around Y)
        float heading = MathF.Atan2(forward.X, forward.Z);

        // Pitch (Angle from horizontal plane; positive = nose down in MSFS)
        float horizontalDist = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
        float pitch = MathF.Atan2(-forward.Y, horizontalDist);

        // Bank (Roll around forward axis)
        Vector3 worldUp = Vector3.UnitY;
        Vector3 flatRight = Vector3.Normalize(Vector3.Cross(worldUp, forward));
        Vector3 flatUp = Vector3.Cross(forward, flatRight);
        float bank = MathF.Atan2(Vector3.Dot(right, flatUp), Vector3.Dot(right, flatRight));

        return new Vector3(pitch, bank, heading);
    }
}

// Then in the update loop, do something like:
    float dt = 1.0f / data.fFrameRate;
    
    // Read your input axes (e.g., WASD + QE + Mouse/Controller)
    Vector3 moveInput = ReadTranslationInput(); // (-1..1 for X, Y, Z)
    Vector3 rotInput  = ReadRotationInput();    // (-1..1 for Pitch, Yaw, Roll)

    _cameraController.Update(moveInput, rotInput, moveSpeed: 10.0f, rotSpeed: 1.5f, dt);
    Vector3 pbh = _cameraController.GetPbhRadians();

    SIMCONNECT_DATA_CAMERA camData = new SIMCONNECT_DATA_CAMERA
    {
        // AIRCRAFT moves relative to the user plane's datum (in meters)
        // Use WORLD for global coordinates (Lat/Lon/Ellipsoid Alt)
        Referential = (uint)SIMCONNECT_POSITION_REFERENTIAL.AIRCRAFT,
        
        Pos = new SIMCONNECT_DATA_XYZ
        {
            x = _cameraController.Position.X,
            y = _cameraController.Position.Y,
            z = _cameraController.Position.Z
        },
        Pbh = new SIMCONNECT_DATA_PBH
        {
            Pitch   = pbh.X,
            Bank    = pbh.Y,
            Heading = pbh.Z
        },
        Fov = _cameraController.Fov
    };
Use AI code with caution!*/
        private readonly CamerazmoStatus status;

        internal float pitchControl;
        internal float yawControl;
        internal float aftForeControl;
        internal float leftRightControl;
        internal float upDownControl;
        internal bool isResetRequired;

        internal float Normalise(double value) => value < 0.48 || value > 0.52 ? (float)value * 2.0f - 1.0f : 0.0f;

        internal bool ApplyIfRequired(ExtendedSimConnect simConnect)
        {
// One of the things that's confusing us is that we're moving in relation to the datum, not where the camera is currently pointing...
            var data = status.CurrentData;
            uint mask = (uint)SIMCONNECT_CAMERA_DATA_MASK.NONE;
Console.WriteLine($"pitch {pitchControl} yaw {yawControl} aft-fore {aftForeControl} l-r {leftRightControl} u-p {upDownControl}");
//TODO: apply some sort of limits to how far away from the 0 points on each axis we're willing to go
            if (aftForeControl != 0.0)
            {
                data.Position.z -= aftForeControl;
                mask |= (uint)SIMCONNECT_CAMERA_DATA_MASK.POSITION;
            }
            if (leftRightControl != 0.0)
            {
                data.Position.x -= leftRightControl;
                mask |= (uint)SIMCONNECT_CAMERA_DATA_MASK.POSITION;
            }
            if (upDownControl != 0.0)
            {
                data.Position.y -= upDownControl;
                mask |= (uint)SIMCONNECT_CAMERA_DATA_MASK.POSITION;
            }

            if (yawControl != 0.0)
            {
                data.Pbh.Heading = (data.Pbh.Heading + 180 + yawControl) % 360 - 180;
                mask |= (uint)SIMCONNECT_CAMERA_DATA_MASK.ROTATION;
            }
            if (pitchControl != 0.0)
            {
                data.Pbh.Pitch = (data.Pbh.Pitch + 90 + pitchControl) % 180 - 90;
                mask |= (uint)SIMCONNECT_CAMERA_DATA_MASK.ROTATION;
            }

            if (isResetRequired)
            {
                mask = (uint)SIMCONNECT_CAMERA_DATA_MASK.POSITION | (uint)SIMCONNECT_CAMERA_DATA_MASK.ROTATION;
                data.Position.x = data.Position.y = data.Position.z = 0;
                data.Pbh.Pitch = data.Pbh.Bank = data.Pbh.Heading = 0;
                isResetRequired = false;
            }

            if (mask == (uint)SIMCONNECT_CAMERA_DATA_MASK.NONE)
                return false;

Console.WriteLine($"set mask {mask}");
            status.SetData(simConnect, data, mask);
            return true;
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class CameraController : IOnSimFrame
    {
        private readonly CamerazmoStatus status;
        private readonly ApplyCameraControlInputs inputs;

        private int framesBeforeRefresh = 0;

        public void OnFrame(ExtendedSimConnect simConnect, SIMCONNECT_RECV_EVENT_FRAME @event)
        {
            if (status.IsAcquired && inputs.ApplyIfRequired(simConnect))
                framesBeforeRefresh = 30;
            else if (framesBeforeRefresh > 0)
                --framesBeforeRefresh;
            else
            {
                status.RefreshCameraData(simConnect);
                framesBeforeRefresh = 10;
            }
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class SetCameraUsingDefinition : ISettable<string>
    {
        public string GetId() => "useCameraDef";
        private readonly CamerazmoStatus status;

        public void SetInSim(ExtendedSimConnect simConnect, string? value)
        {
            if (value != null)
                simConnect.CameraSetUsingCameraDefinition(value);
            status.RefreshCameraData(simConnect);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class CameraResetControl : IButtonCallback<T16000mHotas>
    {
        private readonly ApplyCameraControlInputs inputs;
        public int GetButton() => T16000mHotas.BUTTON_MINISTICK;
        public void OnRelease(ExtendedSimConnect _) => inputs.isResetRequired = true;
    }

    [Component, RequiredArgsConstructor]
    public partial class CameraHeightControl : IAxisCallback<T16000mHotas>
    {
        private readonly ApplyCameraControlInputs inputs;
        public int GetAxis() => T16000mHotas.AXIS_MINISTICK_VERTICAL;
        public void OnChange(ExtendedSimConnect simConnect, double old, double @new) => inputs.upDownControl = inputs.Normalise(@new);
    }

    [Component, RequiredArgsConstructor]
    public partial class CameraPitchControl : IAxisCallback<TmFerrariGamepad>
    {
        private readonly ApplyCameraControlInputs inputs;
        public int GetAxis() => TmFerrariGamepad.AXIS_LEFT_STICK_PITCH;
        public void OnChange(ExtendedSimConnect simConnect, double old, double @new) => inputs.pitchControl = inputs.Normalise(@new);
    }

    [Component, RequiredArgsConstructor]
    public partial class CameraYawControl : IAxisCallback<TmFerrariGamepad>
    {
        private readonly ApplyCameraControlInputs inputs;
        public int GetAxis() => TmFerrariGamepad.AXIS_LEFT_STICK_ROLL;
        public void OnChange(ExtendedSimConnect simConnect, double old, double @new) => inputs.yawControl = inputs.Normalise(@new);
    }

    [Component, RequiredArgsConstructor]
    public partial class CameraSlewZControl : IAxisCallback<TmFerrariGamepad>
    {
        private readonly ApplyCameraControlInputs inputs;
        public int GetAxis() => TmFerrariGamepad.AXIS_RIGHT_STICK_PITCH;
        public void OnChange(ExtendedSimConnect simConnect, double old, double @new) => inputs.aftForeControl = inputs.Normalise(@new);
    }

    [Component, RequiredArgsConstructor]
    public partial class CameraSlewXControl : IAxisCallback<TmFerrariGamepad>
    {
        private readonly ApplyCameraControlInputs inputs;
        public int GetAxis() => TmFerrariGamepad.AXIS_RIGHT_STICK_ROLL;
        public void OnChange(ExtendedSimConnect simConnect, double old, double @new) => inputs.leftRightControl = inputs.Normalise(@new);
    }

    [Component, RequiredArgsConstructor]
    public partial class TestCameraFov : IAxisCallback<T16000mHotas>
    {
        private readonly CamerazmoStatus status;

        public int GetAxis() => T16000mHotas.AXIS_WHEEL;

        public void OnChange(ExtendedSimConnect simConnect, double old, double @new)
        {
            if (!status.IsAcquired) return;
Console.WriteLine($"**--** @new {@new}");
            SIMCONNECT_DATA_CAMERA data = new SIMCONNECT_DATA_CAMERA {
                //PositionReferential = SIMCONNECT_POSITION_REFERENTIAL.EYEPOINT,
                PositionReferential = SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT_DATUM, // -- both SIMOBJECT and _CDATUM seem the same for the Fenix
                PositionReferentialObjectId = (uint)SimConnect.SIMCONNECT_OBJECT_ID_USER,
                // Other referentials: SIMOBJECT, SIMOBJECT_DATUM, WORLD (lat-lon-alt specified where?)
                // Distances are expressed in metres
                // x is left/right, with + being left(!)
                // y is up/down, with + being up
                // z is fore/aft with + being fore
                // Note that the eyepoint in the Fenix is actually where the pilot's bum sits, and in the A330 it's in the cabin!
                //Position = new SIMCONNECT_DATA_XYZ { x = 0.0, y = 0.0, z = 15.0 * (@new - 0.5) },
                // Other things we could set:
                //SIMCONNECT_DATA_XYZ TargetedPos // "TARGETED"
                //SIMCONNECT_DATA_PBH Pbh // "ROTATION" pitch/bank/heading - only one of this and "TARGETED" can be set at a time
                // Heading is 0 for front to -180/180 behind
                // Pitch is 0 for level, +90 straight down, -90 straight up
                // Roll is 0 for level, +180 eyepoint right (world left) until inverted, -180 eyepoint left (world right) until inverted
                //SIMCONNECT_POSITION_REFERENTIAL RotationReferential
                //uint RotationReferentialObjectId
                Fov = (@new + 0.5) * 2 // 1 is "normal", at least for the Pilot view, 0.01 is zoomed in to max, 2.01 is zoomed out to max
            };
// Data mask values: NONE (not useful!), POSITION, ROTATION, TARGETED, FOV; REFERENTIAL is not supplied and is probably implied
            SIMCONNECT_CAMERA_DATA_MASK mask = SIMCONNECT_CAMERA_DATA_MASK.FOV;
            simConnect.CameraSet(data, (uint)mask);
        }
    }
}

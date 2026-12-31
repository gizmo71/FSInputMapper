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

        internal void RefreshCameraData(SimConnect simConnect) => simConnect.CameraGet((uint) SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT_DATUM);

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
        private readonly CamerazmoStatus status;

        internal float pitchControl;
        internal float yawControl;
        internal float aftForeControl;
        internal float leftRightControl;
        internal float upDownControl;
        internal bool isResetRequired;

        internal float Normalise(double value) => value < 0.48 || value > 0.52 ? (float)value * 2.0f - 1.0f : 0.0f;

private string old = "";
        internal bool ApplyIfRequired(ExtendedSimConnect simConnect)
        {
// One of the things that's confusing us is that we're moving in relation to the datum, not where the camera is currently pointing...
            var data = status.CurrentData;
if (data.PositionReferential != SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT_DATUM || data.PositionReferentialObjectId != 0)
    Console.Error.WriteLine($"wanted {SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT_DATUM} but got {data.PositionReferential} for object {data.PositionReferentialObjectId}");
data.PositionReferential = SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT_DATUM;
            uint mask = (uint)SIMCONNECT_CAMERA_DATA_MASK.NONE;
//TODO: apply some sort of limits to how far away from the 0 points on each axis we're willing to go
var @new = $"pitch {pitchControl} yaw {yawControl} aft-fore {aftForeControl} l-r {leftRightControl} u-p {upDownControl}";
if (@new != old) { Console.WriteLine(@new); old = @new; }
            if (aftForeControl != 0.0 || leftRightControl != 0.0)
            {
                var headingSineCosine = Math.SinCos(Double.DegreesToRadians(data.Pbh.Heading));
                var deltaZ = aftForeControl * headingSineCosine.Cos + leftRightControl * headingSineCosine.Sin;
                var deltaX = leftRightControl * headingSineCosine.Cos - aftForeControl * headingSineCosine.Sin;
                data.Position.z -= deltaZ;
                data.Position.x -= deltaX;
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
                data.Pbh.Pitch = (data.Pbh.Pitch + 90 - pitchControl) % 180 - 90;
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
                PositionReferentialObjectId = (uint)SimConnect.SIMCONNECT_OBJECT_ID_USER_AIRCRAFT,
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
                // Heading is 0 for front to -180 left/180 right behind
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

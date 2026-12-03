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
        private bool _isAcquired;
        public bool IsAcquired { get => _isAcquired; }

        public void OnConnected(ExtendedSimConnect simConnect)
        {
            _isAcquired = false;
            simConnect.OnRecvCameraStatus += ReceiveCameraStatus;
            simConnect.SubscribeToCameraStatusUpdate();
        }

        private void ReceiveCameraStatus(SimConnect simConnect, SIMCONNECT_RECV_CAMERA_STATUS data)
        {
            bool _newState = data.acquiredState == 1 && data.bGameControlled == 0;
            if (_newState != _isAcquired) {
                _isAcquired = _newState;
                simConnect.CameraGet((uint) SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT);
Console.Error.WriteLine($"Camera API Status: is it? {_isAcquired} - raw data: acqSt {data.acquiredState} gameCont? {data.bGameControlled} dwId {data.dwID} version {data.dwVersion}");
            }
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class ExperimentalCameraToggle : IButtonCallback<TmFerrariGamepad>, IOnSimConnect, IOnAircraftLoaded
    {
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;
        private readonly CamerazmoStatus status;

        public void OnConnected(ExtendedSimConnect simConnect)
        {
            simConnect.OnRecvCameraDefinitionList += ReceiveCameraDefinitions;
            simConnect.OnRecvCameraData += ReceiveCameraData;
        }

        public void OnAircraftLoaded(ExtendedSimConnect simConnect) => simConnect.EnumerateCameraDefinitions();

        public int GetButton() => TmFerrariGamepad.BUTTON_LEFT_STICK;

        // This locks out all other camera control by default.
        public void OnPress(ExtendedSimConnect simConnect) {
            if (status.IsAcquired)
                simConnect.CameraRelease(null);
            else
                simConnect.CameraAcquire("Controlzmo");
            simConnect.CameraGet((uint)SIMCONNECT_POSITION_REFERENTIAL.EYEPOINT);
        }

        private void ReceiveCameraData(SimConnect sender, SIMCONNECT_RECV_CAMERA_DATA data)
        {
            hub.Clients.All.SetFromSim("camera", String.Join("\n", [
                $"posRef={data.CameraData.PositionReferential} on {data.CameraData.PositionReferentialObjectId}; FOV={data.CameraData.Fov:F2}",
                $"right={data.CameraData.Position.x:F3}m up={data.CameraData.Position.y:F3}m fore={data.CameraData.Position.z:F3}m",
                $"rotRef={data.CameraData.RotationReferential} on {data.CameraData.RotationReferentialObjectId}",
                $"pitchDown={data.CameraData.Pbh.Pitch:F3}, yawRight={data.CameraData.Pbh.Bank:F3}, rollLeft={data.CameraData.Pbh.Heading:F3}",
                // Rarely used?
                $"tRight={data.CameraData.TargetedPos.x:F2}m, tUp={data.CameraData.TargetedPos.y:F2}m tFore={data.CameraData.TargetedPos.z:F2}m",
            ]));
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
    public partial class SetCameraUsingDefinition : ISettable<string>, IOnSimFrame
    {
        public string GetId() => "useCameraDef";

        public void SetInSim(ExtendedSimConnect simConnect, string? value)
        {
            if (value != null)
                simConnect.CameraSetUsingCameraDefinition(value);
        }

        private int framesToWait = 0;
        public void OnFrame(ExtendedSimConnect simConnect, SIMCONNECT_RECV_EVENT_FRAME data)
        {
            if (framesToWait-- > 0) return;
            framesToWait = 15;
            simConnect.CameraGet((uint)SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT_DATUM);
        }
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
                /*PositionReferential = SIMCONNECT_POSITION_REFERENTIAL.SIMOBJECT, //_DATUM -- both seem the same for the Fenix
                  PositionReferentialObjectId = (uint)SimConnect.SIMCONNECT_OBJECT_ID_USER,*/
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
                //SIMCONNECT_POSITION_REFERENTIAL RotationReferential
                //uint RotationReferentialObjectId
                Fov = @new + 0.5 // 1 is "normal", at least for the Pilot view, 0.01 is zoomed in to max, 2.01 is zoomed out to max
            };
// Data mask values: NONE (not useful!), POSITION, ROTATION, TARGETED, FOV; REFERENTIAL is not supplied and is probably implied
            SIMCONNECT_CAMERA_DATA_MASK mask = SIMCONNECT_CAMERA_DATA_MASK.FOV;
            simConnect.CameraSet(data, (uint)mask);
        }
    }
}

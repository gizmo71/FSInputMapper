using Controlzmo.Hubs;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using Microsoft.AspNetCore.SignalR;
using Microsoft.FlightSimulator.SimConnect;
using SimConnectzmo;
using System;
using System.Runtime.InteropServices;

namespace Controlzmo.Systems
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct YellowElectricPumpData
    {
        [SimVar("L:A32NX_OVHD_HYD_EPUMPY_PB_IS_AUTO", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isAutoA32nx;
        [SimVar("L:A32NX_OVHD_HYD_EPUMPY_PB_HAS_FAULT", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isFaultA32nx;
        [SimVar("L:INI_ENG2_YELLOW_ELEC_PUMP_PB", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isOnIni;
        [SimVar("L:INI_HYD_ELEC3_OVERRIDE", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isOnIni343;
        [SimVar("L:I_OH_HYD_YELLOW_ELEC_PUMP_U", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isFaultFenix;
        [SimVar("L:I_OH_HYD_YELLOW_ELEC_PUMP_L", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isOnFenix;
    };

    [Component, RequiredArgsConstructor]
    public partial class YellowElectricPumpButton : DataListener<YellowElectricPumpData>, IRequestDataOnOpen, ISettable<bool>
    {
        private readonly JetBridgeSender sender;
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;

        public string GetId() => "yellowElectricPump";
        public SIMCONNECT_PERIOD GetInitialRequestPeriod() => SIMCONNECT_PERIOD.VISUAL_FRAME;

        public override void Process(ExtendedSimConnect simConnect, YellowElectricPumpData data) {
            var isFault = false;
            var isOn = false;
            if (simConnect.IsIni343) isOn = data.isOnIni343 == 1;
            else if (simConnect.IsIniBuilds) isOn = data.isOnIni == 1;
            else if (simConnect.IsFenix) { isOn = data.isOnFenix != 0; isFault = data.isFaultFenix != 0; }
            else if (simConnect.IsA32NX) { isOn = data.isAutoA32nx == 0; isFault = data.isFaultA32nx != 0;}
            string colour = "";
            if (isFault) colour = "red";
            else if (isOn) colour = "white";
            hub.Clients.All.SetColour(GetId(), colour);
        }

        public void SetInSim(ExtendedSimConnect simConnect, bool isPressed) {
            if (simConnect.IsIniBuilds && isPressed)
            {
                var lvar = simConnect.IsIni343 ? "INI_HYD_ELEC3_OVERRIDE" : "INI_ENG2_YELLOW_ELEC_PUMP_PB";
                sender.Execute(simConnect, $"(L:{lvar}) ! (>L:{lvar})");
            }
            else if (simConnect.IsFenix)
                sender.Execute(simConnect, "(L:S_OH_HYD_YELLOW_ELEC_PUMP) ++ (>L:S_OH_HYD_YELLOW_ELEC_PUMP)");
            else if (simConnect.IsA32NX && isPressed)
                sender.Execute(simConnect, "(L:A32NX_OVHD_HYD_EPUMPY_PB_IS_AUTO, Bool) ! (>L:A32NX_OVHD_HYD_EPUMPY_PB_IS_AUTO)");
        }
    }
}

using Controlzmo.Hubs;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.FlightSimulator.SimConnect;
using SimConnectzmo;
using System;
using System.Runtime.InteropServices;

namespace Controlzmo.Systems.Lights
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct StrobeLightData
    {
        [SimVar("L:LIGHTING_STROBE_0", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 fbw;
        [SimVar("L:S_OH_EXT_LT_STROBE", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 fenix;
        [SimVar("L:INI_LIGHTS_STROBE", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 ini350;
        [SimVar("L:INI_STROBE_LIGHT_SWITCH", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 ini;
        [SimVar("L:MSATR_ELTS_STROBE", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 atr;
        [SimVar("LIGHT STROBE", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 standardSwitch;
        [SimVar("LIGHT STROBE ON", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 standardOrOn;
    }

    [Component, RequiredArgsConstructor]
    public partial class StrobeLightSystem : DataListener<StrobeLightData>, IRequestDataOnOpen, ISettable<bool>
    {
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;
        private readonly JetBridgeSender sender;

        public string GetId() => "lightsStrobe";
        public SIMCONNECT_PERIOD GetInitialRequestPeriod() => SIMCONNECT_PERIOD.VISUAL_FRAME;

        public override void Process(ExtendedSimConnect sc, StrobeLightData data)
        {
            bool? value;
            if (sc.IsFenix)
                value = data.fenix == 2;
            else if (sc.IsIni350)
                value = data.ini350 switch { 0 => true, 2 => false, _ => null };
            else if (sc.IsIniBuilds)
                value = data.ini == 0;
            else if (sc.IsAtr)
                value = data.atr == 1;
            else if (sc.IsFBW)
                value = data.fbw switch { 0 => true, 2 => false, _ => null };
            else
                value = data.standardSwitch != 0;
            hub.Clients.All.SetFromSim(GetId(), value);
        }

        public void SetInSim(ExtendedSimConnect simConnect, bool isOn)
        {
            if (simConnect.IsA380X || simConnect.IsA32NX)
                sender.Execute(simConnect, $"{(isOn ? 0 : 2)} (>B:LIGHTING_STROBE_0_SET)");
            else if (simConnect.IsFBW)
            {
                var set = isOn ? 1 : 0;
                var auto = set;
                var value = isOn ? 0 : 2;
                sender.Execute(simConnect, $"{auto} (>L:STROBE_0_Auto) {set} 0 r (>K:2:STROBES_SET) {value} (>L:LIGHTING_STROBE_0)");
            }
            else if (simConnect.IsFenix)
                sender.Execute(simConnect, $"{(isOn ? 2 : 0)} (>L:S_OH_EXT_LT_STROBE)");
            else if (simConnect.IsIni350)
                sender.Execute(simConnect, $"{(isOn ? 0 : 2)} (>B:AIRLINER_LIGHTS_EXT_STROBE_SET)");
            else if (simConnect.IsIniBuilds)
                sender.Execute(simConnect, $"{(isOn ? 0 : 2)} (>L:INI_STROBE_LIGHT_SWITCH)");
            else if (simConnect.IsAtr)
                sender.Execute(simConnect, $"{(isOn ? 1 : 0)} (>L:MSATR_ELTS_STROBE)");
            else
                sender.Execute(simConnect, $"{(isOn ? 1 : 0)} (>K:STROBES_SET)");
        }
    }
}

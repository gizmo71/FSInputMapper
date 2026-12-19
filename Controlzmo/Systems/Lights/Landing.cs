using Controlzmo.Hubs;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using Microsoft.AspNetCore.SignalR;
using Microsoft.FlightSimulator.SimConnect;
using SimConnectzmo;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Controlzmo.Systems.Lights
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct LandingLightData
    {
        [SimVar("LIGHT LANDING:2", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int a339;
        [SimVar("L:LIGHTING_LANDING_1", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int b789Centre;
        [SimVar("L:LIGHTING_LANDING_2", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int fbw787Left;
        [SimVar("L:LIGHTING_LANDING_3", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int fbw787Right;
        [SimVar("L:A320_LANDING_LIGHT_SWITCH_LEFT", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int iniLeft;
        [SimVar("L:A320_LANDING_LIGHT_SWITCH_RIGHT", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int iniRight;
        [SimVar("L:INI_LANDING_LIGHT_SWITCH", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int ini;
        [SimVar("L:INI_LIGHTS_LANDING", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int ini350;
        [SimVar("L:S_OH_EXT_LT_LANDING_L", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int fenixLeft;
        [SimVar("L:S_OH_EXT_LT_LANDING_R", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int fenixRight;
        [SimVar("L:MSATR_ELTS_LDG_LEFT", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int atrLeft;
        [SimVar("L:MSATR_ELTS_LDG_RIGHT", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int atrRight;
    }

    [Component, RequiredArgsConstructor]
    public partial class LandingLightSystem : DataListener<LandingLightData>, IRequestDataOnOpen, ISettable<bool>
    {
        private readonly JetBridgeSender sender;
        private readonly LightState state;
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;

        public string GetId() => "landingLight";
        public SIMCONNECT_PERIOD GetInitialRequestPeriod() => SIMCONNECT_PERIOD.VISUAL_FRAME;

        public override void Process(ExtendedSimConnect sc, LandingLightData data)
        {
            IEnumerable<bool?> subValues = [];
            if (sc.IsFenix)
                subValues = new int[] { data.fenixLeft, data.fenixRight }.Select(FromFenixSwitch);
            else if (sc.IsA380X)
                subValues = [data.fbw787Left != 0];
            else if (sc.IsA339)
                subValues = [data.a339 == 1];
            else if (sc.IsFBW)
                subValues = new int[] { data.fbw787Left, data.fbw787Right }.Select(FromIniFbwSwitch);
            else if (sc.IsB78x)
                subValues = [data.fbw787Left != 0, data.fbw787Right != 0, data.b789Centre != 0];
            else if (sc.IsIni321 || sc.IsIni320)
                subValues = new int[] { data.iniLeft, data.iniRight }.Select(FromIniFbwSwitch);
            else if (sc.IsIni350)
                subValues = [data.ini350 != 0];
            else if (sc.IsIniBuilds)
                subValues = [data.ini != 0];
            else if (sc.IsAtr)
                subValues = [data.atrLeft == 1, data.atrRight == 1];
            bool? value = subValues.SingleDistinctValueOrNull();
            if (value != null) state.IsLandingOn = (bool)value;
            hub.Clients.All.SetFromSim(GetId(), value);
        }

        private static bool? FromFenixSwitch(int raw) => raw switch { 0 => (bool?) false, 2 => true, _ => null };
        private static bool? FromIniFbwSwitch(int raw) => raw switch { 2 => (bool?) false, 0 => true, _ => null };

        public void SetInSim(ExtendedSimConnect simConnect, bool isOn)
        {
            if (simConnect.IsA380X)
            {
                var landingCode = isOn ? 1 : 0;
                var noseCode = state.IsTaxiOn ? (isOn ? 0u : 1u) : 2u;
                sender.Execute(simConnect, $"{landingCode} (>B:LIGHTING_LANDING_2_SET) {noseCode} (>B:LIGHTING_LANDING_1_SET)");
            }
            else if (simConnect.IsA339)
            {
                var noseCode = state.IsTaxiOn ? (isOn ? 0u : 1u) : 2u;
                sender.Execute(simConnect, $"{(isOn ? 1 : 0)} d 3 r (>K:2:LANDING_LIGHTS_SET) 2 r (>K:2:LANDING_LIGHTS_SET) {noseCode} (>B:LIGHTING_LANDING_1_SET)");
            }
            else if (simConnect.IsFBW)
            {
                var noseCode = state.IsTaxiOn ? (isOn ? 0u : 1u) : 2u;
                sender.Execute(simConnect, $"{(isOn ? 0 : 2)} d (>B:LIGHTING_LANDING_2_SET) (>B:LIGHTING_LANDING_3_SET) {noseCode} (>B:LIGHTING_LANDING_1_SET)");
            }
            else if (simConnect.IsB78x)
            {
                var landingCode = isOn ? 1 : 0;
                sender.Execute(simConnect, $"{landingCode} d d 1 r (>K:2:LANDING_LIGHTS_SET) 2 r (>K:2:LANDING_LIGHTS_SET) 3 r (>K:2:LANDING_LIGHTS_SET)");
            }
            else if (simConnect.IsFenix)
            {
                var landingCode = isOn ? 2u : 0u;
                var noseCode = state.IsTaxiOn ? (isOn ? 2u : 1u) : 0u;
                sender.Execute(simConnect, $"{landingCode} (>L:S_OH_EXT_LT_LANDING_L) {landingCode} (>L:S_OH_EXT_LT_LANDING_R) {noseCode} (>L:S_OH_EXT_LT_NOSE)");
            }
            else if (simConnect.IsIni350)
            {
                var noseCode = state.IsTaxiOn ? (isOn ? 0u : 1u) : 2u;
                sender.Execute(simConnect, $"{(isOn ? 1 : 0)} (>B:AIRLINER_LIGHTS_EXT_LANDING_SET) {noseCode} (>B:AIRLINER_LIGHTS_EXT_NOSE_SET)");
            }
            else if (simConnect.IsIniBuilds)
            {
                var isA330A340 = simConnect.IsIni330 || simConnect.IsIni343;
                var landingCode = isOn ? 0u : 2u;
                if (isA330A340) landingCode = 1 - landingCode / 2;
                var noseCode = state.IsTaxiOn ? (isOn ? 0u : 1u) : 2u;
                var mainRpn = isA330A340 ? "(>L:INI_LANDING_LIGHT_SWITCH)" : "d (>L:A320_LANDING_LIGHT_SWITCH_LEFT) (>L:A320_LANDING_LIGHT_SWITCH_RIGHT)";
                sender.Execute(simConnect, $"{landingCode} {mainRpn} {noseCode} (>L:INI_TAXI_LIGHT_SWITCH)");
            }
            else if (simConnect.IsAtr)
            {
                int code = isOn ? 1 : 0;
                sender.Execute(simConnect, $"{code} (>L:MSATR_ELTS_LDG_LEFT) {code} (>L:MSATR_ELTS_LDG_RIGHT)");
            }
            state.IsLandingOn = isOn;
        }
    }
}

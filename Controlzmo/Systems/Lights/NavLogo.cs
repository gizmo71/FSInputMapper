using Controlzmo.Hubs;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using Microsoft.AspNetCore.SignalR;
using Microsoft.FlightSimulator.SimConnect;
using SimConnectzmo;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Controlzmo.Systems.Lights
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct LogoNavData
    {
        [SimVar("L:S_OH_EXT_LT_NAV_LOGO", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int fenix;
        [SimVar("L:INI_LOGO_LIGHT_SWITCH", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int ini;
        [SimVar("L:INI_LIGHTS_LOGO", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int ini350Logo; // 2 off, 1 auto (the default?), 0 on
        [SimVar("L:INI_LIGHTS_NAV", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int ini350Nav; // 2 off, 1 '2', 2 '1' (yes, really, FFS!)
        [SimVar("L:MSATR_ELTS_LOGO", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int atrLogo;
        [SimVar("L:MSATR_ELTS_NAV", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int atrNav;
        [SimVar("LIGHT LOGO", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int logo;
        [SimVar("LIGHT NAV", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public int nav;
    };

    [Component]
    public class SetNavLightsEvent : IEvent { public string SimEvent() => "NAV_LIGHTS_SET"; }

    [Component]
    public class SetLogoLightsEvent : IEvent { public string SimEvent() => "LOGO_LIGHTS_SET"; }

    [Component, RequiredArgsConstructor]
    public partial class LogoNavLightsSetter : DataListener<LogoNavData>, IRequestDataOnOpen, ISettable<bool>
    {
        private readonly SetLogoLightsEvent setLogoLightsEvent;
        private readonly SetNavLightsEvent setNavLightsEvent;
        private readonly JetBridgeSender sender;
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;

        public string GetId() => "lightsLogoNav";
        public SIMCONNECT_PERIOD GetInitialRequestPeriod() => SIMCONNECT_PERIOD.VISUAL_FRAME;

        public override void Process(ExtendedSimConnect sc, LogoNavData data)
        {
            IEnumerable<bool?> subValues = [];
            if (sc.IsFenix)
                subValues = [data.fenix == 1];
            else if (sc.IsIni350)
                subValues = [data.ini350Logo switch { 0 => true, 2 => false, _ => null }, data.ini350Nav < 2];
            else if (sc.IsIniBuilds)
                subValues = [data.ini == 1];
            else if (sc.IsAtr)
                subValues = [data.atrLogo == 1, data.atrNav == 1];
            else
                subValues = [data.logo == 1, data.nav == 1];
            hub.Clients.All.SetFromSim(GetId(), subValues.SingleDistinctValueOrNull());
        }

        public void SetInSim(ExtendedSimConnect simConnect, bool value)
        {
            var state = value ? 1u : 0u;
            if (simConnect.IsFenix)
                sender.Execute(simConnect, $"{state} (>L:S_OH_EXT_LT_NAV_LOGO)");
            else if (simConnect.IsIni350)
                sender.Execute(simConnect, $"{2u - state * 2} (>B:AIRLINER_LIGHTS_EXT_LOGO_SET) {2u - state * 2} (>B:AIRLINER_LIGHTS_EXT_NAV_SET)");
            else if (simConnect.IsIniBuilds)
                sender.Execute(simConnect, $"{2u - state} (>L:INI_LOGO_LIGHT_SWITCH)");
            else if (simConnect.IsAtr)
                sender.Execute(simConnect, $"{state} (>L:MSATR_ELTS_NAV) {state} (>L:MSATR_ELTS_LOGO)");
            else if (simConnect.IsA32NX)
                sender.Execute(simConnect, $"{state} (>L:A32NX_LIGHTS_NAV_LOGO)");
            else
            {
                simConnect.SendEvent(setNavLightsEvent, state);
//TODO: do we actually need to split the logo light out properly anyway because of the ATR?
                if (simConnect.IsA380X)
                    sender.Execute(simConnect, $"{2u - state} (>B:LIGHTING_LOGO_0_SET)");
                else
                    simConnect.SendEvent(setLogoLightsEvent, state);
            }
        }
    }
}

using Controlzmo.Hubs;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using Microsoft.AspNetCore.SignalR;
using Microsoft.FlightSimulator.SimConnect;
using SimConnectzmo;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Controlzmo.Systems.Apu
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct ApuMasterData
    {
        [SimVar("L:A32NX_OVHD_APU_MASTER_SW_PB_IS_ON", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuMasterOn;
        [SimVar("L:I_OH_ELEC_APU_MASTER_L", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuMasterOnFenix;
        [SimVar("L:INI_APU_MASTER_SWITCH", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuMasterOnIni;
        [SimVar("L:A32NX_OVHD_APU_MASTER_SW_PB_HAS_FAULT", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuFault;
        [SimVar("L:I_OH_ELEC_APU_MASTER_U", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuFaultFenix;
        [SimVar("L:INI_APU_MASTER_FAULT", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuFaultIni; // Not sure this can ever be set!
        [SimVar("L:XMLVAR_APU_StarterKnob_Pos", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 b787switch; // 0 off, 1 on, 2 start
    };

    [Component, RequiredArgsConstructor]
    public partial class ApuMasterButton : DataListener<ApuMasterData>, IRequestDataOnOpen, ISettable<object?>
    {
        private readonly JetBridgeSender sender;
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;

        [Property]
        private Boolean _isOn;

        public string GetId() => "apuMasterPress";
        public SIMCONNECT_PERIOD GetInitialRequestPeriod() => SIMCONNECT_PERIOD.VISUAL_FRAME;

        public override void Process(ExtendedSimConnect simConnect, ApuMasterData data) {
            if (simConnect.IsFenix)
            {
                data.isApuFault = data.isApuFaultFenix;
                data.isApuMasterOn = data.isApuMasterOnFenix;
            }
            else if (simConnect.IsIniBuilds)
            {
                data.isApuFault = data.isApuFaultIni;
                data.isApuMasterOn = data.isApuMasterOnIni;
            }
            else if (simConnect.IsB78x)
            {
                data.isApuMasterOn = data.b787switch > 0 ? 1 :0;
            }
            _isOn = data.isApuMasterOn == 1 && data.isApuFault == 0;
            string colour = "black";
            if (data.isApuFault != 0) colour = "red";
            else if (_isOn) colour = "blue";
            hub.Clients.All.SetColour(GetId(), colour);
        }

        public void SetInSim(ExtendedSimConnect simConnect, object? value) {
            if (simConnect.IsFenix)
                sender.Execute(simConnect, "(L:S_OH_ELEC_APU_MASTER) ! (>L:S_OH_ELEC_APU_MASTER)");
            else if (simConnect.IsFBW)
                sender.Execute(simConnect, "1 (L:A32NX_OVHD_APU_MASTER_SW_PB_IS_ON, Bool) - (>L:A32NX_OVHD_APU_MASTER_SW_PB_IS_ON)");
            else if (simConnect.IsIni350)
                sender.Execute(simConnect, "(>B:AIRLINER_APU_MASTER_SWITCH_TOGGLE)");
            else if (simConnect.IsIniBuilds)
                sender.Execute(simConnect, "(L:INI_APU_MASTER_SWITCH_CMD) ! (>L:INI_APU_MASTER_SWITCH_CMD)");
            else if (simConnect.IsB78x) // Toggles on/off but doesn't start
                sender.Execute(simConnect, "(L:XMLVAR_APU_StarterKnob_Pos) ! (>B:ELECTRICAL_APU_STARTER_Set)");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct ApuStartData
    {
        [SimVar("L:A32NX_OVHD_APU_START_PB_IS_ON", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuStartOn;
        [SimVar("L:I_OH_ELEC_APU_START_L", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuStartOnFenix;
        [SimVar("L:INI_APU_START_BUTTON", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuStartOnIni;
        [SimVar("L:INI_APU_N1", "Number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 apuN1;
        [SimVar("L:A32NX_OVHD_APU_START_PB_IS_AVAILABLE", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuAvail;
        [SimVar("L:I_OH_ELEC_APU_START_U", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuAvailFenix;
        [SimVar("L:INI_APU_AVAILABLE", "bool", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 isApuAvailIni;
        [SimVar("L:XMLVAR_APU_StarterKnob_Pos", "number", SIMCONNECT_DATATYPE.INT32, 0.5f)]
        public Int32 b787switch;
        [SimVar("APU PCT RPM", "percent", SIMCONNECT_DATATYPE.INT32, 4f)]
        public Int32 b787rpm;
    }

    [Component, RequiredArgsConstructor]
    public partial class ApuStartButton : DataListener<ApuStartData>, IRequestDataOnOpen, ISettable<object?>
    {
        private readonly JetBridgeSender sender;
        private readonly IHubContext<ControlzmoHub, IControlzmoHub> hub;

        [Property]
        private Boolean _isAvail;

        public string GetId() => "apuStartPress";
        public SIMCONNECT_PERIOD GetInitialRequestPeriod() => SIMCONNECT_PERIOD.VISUAL_FRAME;

        public override void Process(ExtendedSimConnect simConnect, ApuStartData data) {
            if (simConnect.IsFenix)
            {
                data.isApuAvail = data.isApuAvailFenix;
                data.isApuStartOn = data.isApuStartOnFenix;
            }
            else if (simConnect.IsIniBuilds)
            {
                data.isApuAvail = data.isApuAvailIni;
                data.isApuStartOn = data.isApuStartOnIni * (data.apuN1 < 95 ? 1 : 0);
            }
            else if (simConnect.IsB78x)
            {
                data.isApuAvail = data.b787rpm > 95 ? 1 :0;
                data.isApuStartOn = data.b787switch > 0 && data.b787rpm >= 5 && data.isApuAvail == 0 ? 1 :0;
            }
            _isAvail = data.isApuAvail == 1;
            string colour = "black";
            if (_isAvail) colour = "green";
            else if (data.isApuStartOn != 0) colour = "blue";
            hub.Clients.All.SetColour(GetId(), colour);
        }

        public void SetInSim(ExtendedSimConnect simConnect, object? value) {
            if (simConnect.IsFenix)
                sender.Execute(simConnect, "(L:S_OH_ELEC_APU_START) 2 + (>L:S_OH_ELEC_APU_START)");
            else if (simConnect.IsFBW)
                sender.Execute(simConnect, "(L:A32NX_OVHD_APU_START_PB_IS_AVAILABLE, Bool) if { 1 (>L:A32NX_OVHD_APU_START_PB_IS_ON, Bool) }");
            else if (simConnect.IsIni350)
                sender.Execute(simConnect, "(>B:AIRLINER_APU_START_TOGGLE)");
            else if (simConnect.IsIniBuilds)
                sender.Execute(simConnect, "1 (>L:INI_APU_START_BUTTON_CMD)");
            else if (simConnect.IsB78x)
                sender.Execute(simConnect, "2 (>B:ELECTRICAL_APU_STARTER_Set)");
        }
    }
}

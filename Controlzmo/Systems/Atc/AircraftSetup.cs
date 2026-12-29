using Controlzmo.Hubs;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using SimConnectzmo;
using System;

namespace Controlzmo.Systems.Atc
{
    [Component] public class Com1VolumeSetEvent : IEvent { public string SimEvent() => "COM1_VOLUME_SET"; }
    [Component] public class QuickPreflightEvent : IEvent { public string SimEvent() => "TOOLS_QUICK_PREFLIGHT"; }

    [Component, RequiredArgsConstructor]
    public partial class AircraftSetup : ISettable<string?>
    {
        private readonly JetBridgeSender sender;
        private readonly Com1VolumeSetEvent volume;
        private readonly QuickPreflightEvent quickPreflight;
        private readonly OperationalFlightPlan ofp;
        private Func<int, string> HideYokes = index => $"1 (>L:XMLVAR_YOKEHIDDEN{index})";

        public string GetId() => "initAircraftState";

        public void SetInSim(ExtendedSimConnect simConnect, string? value)
        {
            simConnect.SendEvent(volume, 100);
            simConnect.SendEvent(quickPreflight, 100);

            if (simConnect.IsB78x)
            {
                sender.Execute(simConnect, "(>B:ELECTRICAL_EMERLIGHTS_COVER_CLOSE) (>B:AIRLINER_ATC_MODE_TA)");
                // Annoyingly the master control is pressable but doesn't work
                sender.Execute(simConnect, "25 (>B:LIGHTING_GLARESHIELD_1_Set) 25 (>B:LIGHTING_CABIN_1_Set) 25 (>B:LIGHTING_PANEL_4_Set)");
                LeftAndRight(simConnect, HideYokes);
            }
            else if (simConnect.IsAtr)
            {
                LeftAndRight(simConnect, HideYokes);
                LeftAndRight(simConnect, index => $" 1 (>L:MSATR_MICROPHONE_{(index == 1 ? "LEFT" : "RIGHT")}_HIDDEN)");
                var atrToggleStorm = "(>B:LIGHTING_LIGHTING_SWITCH_STORM_TOGGLE)"; // Bump this to make integrated panel lights work (known bug)
                sender.Execute(simConnect, atrToggleStorm);
                BoundedSet(simConnect, false, "L:MSATR_ILTS_DOME", 1); // 0 bright, 1 dim, 2 off
                // 5 is off, 4 is minimum, down to 0 as brightest
                BoundedSet(simConnect, false, "L:MSATR_ILTS_MIP_PED_KNOB", 4);
                BoundedSet(simConnect, false, "L:MSATR_ILTS_OVHD_KNOB", 4);
                // These are 0 off, 5 minimum, 100 brightest
                BoundedSet(simConnect, true, "L:MSATR_ILTS_READING_CPT", 5);
                BoundedSet(simConnect, true, "L:MSATR_ILTS_CONSOLE_CPT", 5);
                BoundedSet(simConnect, true, "L:MSATR_ILTS_FLOOD_KNOB", 5);
                sender.Execute(simConnect, atrToggleStorm);
            }
            else if (simConnect.IsFenix)
            {
                sender.Execute(simConnect, "0 (>L:S_EFB_VISIBLE_FO) 0 (>L:S_EFB_CHARGING_CABLE_FO) 0 (>L:S_WINDOW_BLINDS_FO) 1.0 (>L:A_MIP_LIGHTING_FLOOD_MAIN)");
                sender.Execute(simConnect, "2 (>L:S_XPDR_OPERATION) 0 (>L:S_COCKPIT_DOOR) 1 (>L:S_XPDR_MODE)");
            }
            else if (simConnect.IsA380X)
                sender.Execute(simConnect, "2 (>L:A32NX_TRANSPONDER_MODE) 1 (>L:A380X_RMP_1_VHF_TX_1)");
            else if (simConnect.IsFBW)
                sender.Execute(simConnect, "2 (>L:A32NX_TRANSPONDER_MODE)");
            else if (simConnect.IsIniBuilds && !simConnect.IsIni321)
            {
                sender.Execute(simConnect, "1 (>L:INI_TCAS_MODE_PEDESTAL) 2 (>L:INI_TCAS_STBY_STATE)");
                if (simConnect.IsIni343 || simConnect.IsIni350)
                {
                    sender.Execute(simConnect, "100 (>L:INI_RMP1_1_VOLUME) 1 (>L:INI_RMP1_1_RECEIVE_SEL) 1 (>L:INI_RMP1_TRANSMIT_CHANNEL)");
                    sender.Execute(simConnect, "(L:INI_COCKPIT_DOOR) if{ (>B:AIRLINER_COCKPIT_DOOR_HANDLE_OUTTER_CS_TOGGLE) }");
                    sender.Execute(simConnect, "(L:INI_LIGHTS_STROBE) 1 == if{ 2 (>B:AIRLINER_LIGHTS_EXT_STROBE_SET) } 0 (>L:INI_HUD_COVER_LEFT)");
                    sender.Execute(simConnect, "(B:AIRLINER_FCU_HUD_BRIGHTNESS_LEFT_Set) 5 < if{ 5 (>B:AIRLINER_FCU_HUD_BRIGHTNESS_LEFT_Set) }");
                }
            }

            ofp.ReadVSpeeds(simConnect);
        }

        private void LeftAndRight(ExtendedSimConnect sc, Func<int, string> generateCommand)
        {
            for (var i = 0; i++ < 2; )
                sender.Execute(sc, generateCommand(i));
        }

        private void BoundedSet(ExtendedSimConnect sc, bool isMinimum, string var, int value)
        {
            sender.Execute(sc, $"{value} ({var}) {(isMinimum ? "max" : "min")} (>{var})");
        }
    }
}

using Controlzmo.GameControllers;
using Controlzmo.SimConnectzmo;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using SimConnectzmo;
using System;
using System.ComponentModel;
using System.Threading;

namespace Controlzmo.Systems.FlightControlUnit
{
    [Component, RequiredArgsConstructor]
    public partial class FcuSpeedMachToggled : IEvent
    {
        private readonly JetBridgeSender sender;
        public string SimEvent() => "A32NX.FCU_SPD_MACH_TOGGLE_PUSH";
        public void SetInSim(ExtendedSimConnect simConnect, bool _)
        {
            if (simConnect.IsFenix)
            {
                for (int i = 0; i < 2; ++i)
                    sender.Execute(simConnect, "(L:S_FCU_SPD_MACH) ++ (>L:S_FCU_SPD_MACH)");
            }
            else if (simConnect.IsIniBuilds)
                sender.Execute(simConnect, "1 (>L:INI_SPD_MACH_BUTTON)");
            else if (simConnect.IsB78x)
                sender.Execute(simConnect, "1 (>B:AUTOPILOT_SPEEDTOGGLE_MODE_Set)");
            else
                simConnect.SendEvent(this);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class FcuSpeedPulled : IEvent
    {
        private readonly JetBridgeSender sender;
        public string SimEvent() => "A32NX.FCU_SPD_PULL";
        public void SetInSim(ExtendedSimConnect simConnect, bool _)
        {
            if (simConnect.IsFenix)
                sender.Execute(simConnect, "(L:S_FCU_SPEED) ++ (>L:S_FCU_SPEED)");
            else if (simConnect.IsIniBuilds)
                sender.Execute(simConnect, "1 (>L:INI_FCU_SELECTED_SPEED_BUTTON)");
            else if (simConnect.IsAtr)
                /*TODO: find out what it's for... sender.Execute(simConnect, "1 (>L:MSATR_FGCP_SPEED_TGT_SEL_LONG)")*/;
            else if (simConnect.IsB78x)
                sender.Execute(simConnect, "(>B:AUTOPILOT_FLC_BUTTON_ON)");
            else
                simConnect.SendEvent(this);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class FcuSpeedPushed : IEvent
    {
        private readonly JetBridgeSender sender;
        public string SimEvent() => "A32NX.FCU_SPD_PUSH";
        public void SetInSim(ExtendedSimConnect simConnect, bool _)
        {
            if (simConnect.IsFenix)
                sender.Execute(simConnect, "(L:S_FCU_SPEED) -- (>L:S_FCU_SPEED)");
            else if (simConnect.IsIniBuilds)
                sender.Execute(simConnect, "1 (>L:INI_FCU_MANAGED_SPEED_BUTTON)");
            else if (simConnect.IsAtr)
                sender.Execute(simConnect, "1 (>L:MSATR_FGCP_SPEED_TGT_SEL)");
            else if (simConnect.IsB78x)
                sender.Execute(simConnect, "(>B:AUTOPILOT_SPEEDMACH_MODE_PUSH)");
            else
                simConnect.SendEvent(this);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class PushPullFcuSpeed : AbstractButtonShortLongPress<UrsaMinorFighterR>
    {
        private readonly FcuSpeedPulled pull;
        private readonly FcuSpeedPushed push;
        public override int GetButton() => UrsaMinorFighterR.BUTTON_LEFT_BASE_ROUND;
        public override void OnLongPress(ExtendedSimConnect simConnect) => pull.SetInSim(simConnect, true);
        public override void OnShortPress(ExtendedSimConnect simConnect) => push.SetInSim(simConnect, true);
    }

    [Component]
    public class FcuSpeedInc : IEvent { public string SimEvent() => "A32NX.FCU_SPD_INC"; }

    [Component]
    public class FcuSpeedDec : IEvent { public string SimEvent() => "A32NX.FCU_SPD_DEC"; }

    [Component, RequiredArgsConstructor]
    public partial class FcuSpeedDelta
    {
        private readonly FcuSpeedInc inc;
        private readonly FcuSpeedDec dec;
        private readonly JetBridgeSender sender;
        private readonly InputEvents inputEvents;
        private readonly FcuDisplayTopLeft fcu;

        private Int32 lvarAdjustment = 0;

        public void SetInSim(ExtendedSimConnect simConnect, Int16 value)
        {
            if (simConnect.IsFenix || simConnect.IsAtr || simConnect.IsB78x) {
                Interlocked.Add(ref lvarAdjustment, value);
                sender.Execute(simConnect, ExecuteLvar);
            }
            else
            {
                while (value != 0)
                {
                    if (simConnect.IsIni330 || simConnect.IsIni337 || simConnect.IsIni343)
                        inputEvents.Send(simConnect, "AIRLINER_MCU_SPEED", (double) Math.Sign(value));
                    else if (simConnect.IsIni350)
                        inputEvents.Send(simConnect, "AIRLINER_FCU_SPD_KNOB", (double) Math.Sign(value));
                    else if (simConnect.IsIniBuilds)
                        inputEvents.Send(simConnect, "INSTRUMENT_FCU_SPD_KNOB", (double) Math.Sign(value));
                    else // FBW and derivatives
                        simConnect.SendEvent(value < 0 ? dec : inc);
                    value -= (short) Math.Sign(value);
                }
            }
        }

        private String? ExecuteLvar(ExtendedSimConnect simConnect)
        {
            var toSend = Interlocked.Exchange(ref lvarAdjustment, 0);
            if (toSend == 0) return null;

            if (simConnect.IsB78x)
                if (fcu.IsMach)
                    return $$"""{{toSend}} sp0 1  (A:AUTOPILOT MACH HOLD VAR:1, mach) 100 * l0 + (>K:2:AP_MACH_VAR_SET)""";
                else
                    return $$"""{{toSend}} sp0 1 (A:AUTOPILOT AIRSPEED HOLD VAR:1, knots) l0 + (>K:2:AP_SPD_VAR_SET)""";

            var lvar = simConnect.IsAtr ? "MSATR_FGCP_TGT_DELTA" : "E_FCU_SPEED";
            var op = toSend < 0 ? "-" : "+";
            return $"(L:{lvar}) {Math.Abs(toSend)} {op} (>L:{lvar})";
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class FcuSpeedRepeatingDoublePress : AbstractRepeatingDoublePress
    {
        private readonly FcuSpeedDelta delta;
        private readonly FcuSpeedMachToggled toggle;

        protected override void UpAction(ExtendedSimConnect? simConnect) => delta.SetInSim(simConnect!, +1);
        protected override void DownAction(ExtendedSimConnect? simConnect) => delta.SetInSim(simConnect!, -1);
        protected override void BothAction(ExtendedSimConnect? simConnect) => toggle.SetInSim(simConnect!, false);
    }

    [Component, RequiredArgsConstructor]
    public partial class IncOrToggleFcuSpeed : RepeatingDoublePressButton<UrsaMinorFighterR, FcuSpeedRepeatingDoublePress>
    {
        [Property]
        private readonly FcuSpeedRepeatingDoublePress _controller;
        int IButtonCallback<UrsaMinorFighterR>.GetButton() => UrsaMinorFighterR.BUTTON_LEFT_BASE_FAR_LEFT_UP;
        AbstractRepeatingDoublePress.Direction RepeatingDoublePressButton<UrsaMinorFighterR, FcuSpeedRepeatingDoublePress>.GetDirection()
            => AbstractRepeatingDoublePress.Direction.Up;
    }

    [Component, RequiredArgsConstructor]
    public partial class DecOrToggleFcuSpeed : RepeatingDoublePressButton<UrsaMinorFighterR, FcuSpeedRepeatingDoublePress>
    {
        [Property]
        private readonly FcuSpeedRepeatingDoublePress _controller;
        int IButtonCallback<UrsaMinorFighterR>.GetButton() => UrsaMinorFighterR.BUTTON_LEFT_BASE_FAR_LEFT_DOWN;
        AbstractRepeatingDoublePress.Direction RepeatingDoublePressButton<UrsaMinorFighterR, FcuSpeedRepeatingDoublePress>.GetDirection()
            => AbstractRepeatingDoublePress.Direction.Down;
    }
}

using Controlzmo.GameControllers;
using Controlzmo.SimConnectzmo;
using Controlzmo.Systems.Atc;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using Microsoft.FlightSimulator.SimConnect;
using SimConnectzmo;
using System;
using System.Timers;

namespace Controlzmo.Systems.Controls.Engine
{
    // UI: SET ENGINE n FUEL VALVE
    [Component] public class FuelSystemValveCloseEvent : IEvent { public string SimEvent() => "FUELSYSTEM_VALVE_CLOSE"; }
    [Component] public class FuelSystemValveOpenEvent : IEvent { public string SimEvent() => "FUELSYSTEM_VALVE_OPEN"; }

    [Component, RequiredArgsConstructor]
    public partial class EnginerMasterAction
    {
        private readonly FuelSystemValveCloseEvent fuelSystemValveClose;
        private readonly FuelSystemValveOpenEvent fuelSystemValveOpen;
        private readonly JetBridgeSender sender;
        private readonly InputEvents inputEvents;
        private readonly AtcAirlineListener sops;

        delegate void SetEngineMaster(ExtendedSimConnect sc, Boolean isOn, uint engineId);

        private void SetFenix(ExtendedSimConnect sc, Boolean isOn, uint engineId)
            => sender.Execute(sc, $"{(isOn ? 1u : 0u)} (>L:S_ENG_MASTER_{engineId})");

        private void SetIni(ExtendedSimConnect sc, Boolean isOn,uint engineId)
            => sender.Execute(sc, $"{(isOn ? 1u : 0u)} (>L:INI_MIXTURE_RATIO{engineId}_HANDLE)");

        private void SetAtr(ExtendedSimConnect sc, Boolean isOn, uint engineId)
            => inputEvents.Send(sc, $"ENGINE_FUEL_LEVER_MIXTURE_{engineId}", isOn ? 1.0 : 0.0);

        private void SetDreamliner(ExtendedSimConnect sc, Boolean isOn, uint engineId)
        {
            inputEvents.Send(sc, $"ENGINE_STARTER_{engineId}", isOn ? 1.0 : 0.0);
            SetDefault(sc, isOn, engineId);
        }
        private void SetDefault(ExtendedSimConnect sc, Boolean isOn, uint engineId)
            => sc.SendEventEx1(isOn ? fuelSystemValveOpen : fuelSystemValveClose, engineId);

        internal void perform(ExtendedSimConnect sc, Boolean isLeft, Boolean isOn)
        {
            var engineId = isLeft ? 1 : 2;
            SetEngineMaster setter;

            if (sc.IsFenix)
                setter = SetFenix;
            else if (sc.IsIni330 || sc.IsIni337 || sc.IsIni343 || sc.IsIni350 || sc.IsIni321)
                setter = SetIni;
            else if (sc.IsAtr)
                setter = SetAtr;
            else if (sc.IsB78x)
                setter = SetDreamliner;
            else
                setter = SetDefault;

/*TODO: the A400M has three positions for each switch, "off", "feather" (used during startup), and "run" (one AVAIL has been shown).
  We should go to "feather" initially (as we do, in fact), but then automatically switch to "run" once it's "up".
 Consider also whatever we end up doing for the ATR... */
            var is4engined = sc.IsIni343 || sc.IsA380X || sc.IsB748 || sc.IsIni400M;
            var first = isLeft ? 1u : (is4engined ? 3u : 2u);
            var last = first + (is4engined ? 1u : 0u);
            var delay = 1;
            for (var engine = first; engine <= last; ++engine) {
                DelayedEngineMasterCommand(sc, setter, isOn, engine, delay);
                delay += (isOn ? sops.SecondsBetweenStarts + 1 : 2) * 1000; // Assumes at most two engines...
            }
        }

        private void DelayedEngineMasterCommand(ExtendedSimConnect sc, SetEngineMaster setter, Boolean isOn, uint engineId, int msDelay)
        {
            var timer = new Timer(msDelay);
            timer.AutoReset = false;
            timer.Elapsed += (object? source, ElapsedEventArgs e) => {
                setter(sc, isOn, engineId);
                timer.Dispose(); // Probably don't need to do this. timer == source
            };
            timer.Start();
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class LeftEngineMaster : IButtonCallback<UrsaMinorThrottle>
    {
        private readonly EnginerMasterAction action;
        public int GetButton() => UrsaMinorThrottle.BUTTON_ENG_MASTER_LEFT_ON;
        public void OnPress(ExtendedSimConnect sc) => action.perform(sc, true, true);
        public void OnRelease(ExtendedSimConnect sc) => action.perform(sc, true, false);
    }

    [Component, RequiredArgsConstructor]
    public partial class RightEngineMaster : IButtonCallback<UrsaMinorThrottle>
    {
        private readonly EnginerMasterAction action;
        public int GetButton() => UrsaMinorThrottle.BUTTON_ENG_MASTER_RIGHT_ON;
        public void OnPress(ExtendedSimConnect sc) => action.perform(sc, false, true);
        public void OnRelease(ExtendedSimConnect sc) => action.perform(sc, false, false);
    }
}

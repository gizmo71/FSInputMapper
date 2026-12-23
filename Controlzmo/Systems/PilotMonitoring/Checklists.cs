using Controlzmo.GameControllers;
using Controlzmo.Systems.JetBridge;
using Lombok.NET;
using SimConnectzmo;

namespace Controlzmo.Systems.PilotMonitoring
{
    [Component, RequiredArgsConstructor]
    public partial class ChecklistPress : IButtonCallback<UrsaMinorFighterR>
    {
        private readonly JetBridgeSender sender;
        public int GetButton() => UrsaMinorFighterR.BUTTON_RIGHT_HAT_PRESS;

        public virtual void OnPress(ExtendedSimConnect sc)
        {
            var command = "1 (>L:A32NX_BTN_CL)";
            if (sc.IsIni350) command = "1 (>L:INI_MCDU1_CL_MENU)";
            sender.Execute(sc, command);
        }

        public virtual void OnRelease(ExtendedSimConnect sc) 
        {
            var command = "0 (>L:A32NX_BTN_CL)";
            if (sc.IsB78x) command = "(>B:AIRLINER_CHKL_1_PUSH)";
            else if (sc.IsIni350) command = "0 (>L:INI_MCDU1_CL_MENU)";
            sender.Execute(sc, command);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class ChecklistUp : IButtonCallback<UrsaMinorFighterR>
    {
        private readonly JetBridgeSender sender;
        public int GetButton() => UrsaMinorFighterR.BUTTON_RIGHT_HAT_UP;
        public virtual void OnPress(ExtendedSimConnect sc) => Set(sc, 1);
        public virtual void OnRelease(ExtendedSimConnect sc) => Set(sc, 0);
        private void Set(ExtendedSimConnect sc, int value)
        {
            var command = $"{value} (>L:{(sc.IsAtr ? "MSATR_EFIS_PROC_UP_1" : "A32NX_BTN_UP")})";
            if (sc.IsIni350 && value == 1) command = "(>B:AIRLINER_ECAM_SCROLL_L_DEC)";
            sender.Execute(sc, command);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class ChecklistDown : IButtonCallback<UrsaMinorFighterR>
    {
        private readonly JetBridgeSender sender;
        public int GetButton() => UrsaMinorFighterR.BUTTON_RIGHT_HAT_DOWN;
        public virtual void OnPress(ExtendedSimConnect sc) => Set(sc, 1);
        public virtual void OnRelease(ExtendedSimConnect sc) => Set(sc, 0);
        private void Set(ExtendedSimConnect sc, int value)
        {
            var command = $"{value} (>L:{(sc.IsAtr ? "MSATR_EFIS_PROC_DN_1" : "A32NX_BTN_DOWN")})";
            if (sc.IsIni350 && value == 1) command = "(>B:AIRLINER_ECAM_SCROLL_L_INC)";
            sender.Execute(sc, command);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class ChecklistTick : IButtonCallback<UrsaMinorFighterR>
    {
        private readonly JetBridgeSender sender;
        public int GetButton() => UrsaMinorFighterR.BUTTON_RIGHT_HAT_FORE;
        public virtual void OnPress(ExtendedSimConnect sc) => Set(sc, 1);
        public virtual void OnRelease(ExtendedSimConnect sc) => Set(sc, 0);
        private void Set(ExtendedSimConnect sc, int value)
        {
            var command = $"{value} (>L:A32NX_BTN_CHECK_RH)";
            if (sc.IsAtr) command = $"{value} (>L:MSATR_EFIS_PROC_VAL_1)";
            else if (sc.IsIni350) command = $"(>B:AIRLINER_ECAM_CHECKLIST_LEFT_{(value == 1 ? "PUSH" : "RELEASE")})";
            sender.Execute(sc, command);
        }
    }

    [Component, RequiredArgsConstructor]
    public partial class ChecklistAbnormal : IButtonCallback<UrsaMinorFighterR>
    {
        private readonly JetBridgeSender sender;
        public int GetButton() => UrsaMinorFighterR.BUTTON_RIGHT_HAT_AFT;
        public virtual void OnPress(ExtendedSimConnect sc) => sender.Execute(sc, "1 (>L:A32NX_BTN_ABNPROC)");
        public virtual void OnRelease(ExtendedSimConnect sc) => sender.Execute(sc, "0 (>L:A32NX_BTN_ABNPROC)");
    }
}

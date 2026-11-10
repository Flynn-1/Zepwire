using Zepwire.Desktop.Shared.Enums;
using Zepwire.Desktop.Shared.Services;

namespace Zepwire.Desktop.Shared.Abstractions;

public interface IKeyboardMouseInput
{
    bool RespectLocalUserForKeyboard { get; set; }
    bool IsBlockInputSupported { get; }
    void Init();
    void SendKeyDown(string key);
    void SendKeyUp(string key);
    void SendMouseMove(double percentX, double percentY, IViewer viewer);
    void SendMouseWheel(int deltaY);
    void SendText(string transferText);
    void ToggleBlockInput(bool toggleOn);
    void SetKeyStatesUp();
    void SendMouseButtonAction(int button, ButtonAction buttonAction, double percentX, double percentY, IViewer viewer);
}

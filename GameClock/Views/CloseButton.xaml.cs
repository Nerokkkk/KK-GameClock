using Button = System.Windows.Controls.Button;

namespace GameClock.Views;

/// <summary>알림창·팝업 오른쪽 위의 작은 X. 포커스를 받지 않는다.</summary>
public partial class CloseButton : Button
{
    public CloseButton() => InitializeComponent();
}

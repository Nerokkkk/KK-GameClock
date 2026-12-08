using System.Windows;

using GameClock.Services;

using UserControl = System.Windows.Controls.UserControl;

namespace GameClock.Views;

/// <summary>설정창의 "TickTick" 탭. 저장한 토큰은 끝 4자리만 보여준다.</summary>
public partial class TickTickTab : UserControl
{
    private TickTickTokenStore? _store;
    private ITickTickClient? _client;

    public TickTickTab() => InitializeComponent();

    public void Initialize(TickTickTokenStore store, ITickTickClient client)
    {
        _store = store;
        _client = client;
        ShowSaved();
    }

    private void ShowSaved()
    {
        var masked = _store?.MaskedToken;
        TxtSaved.Text = masked is null ? "저장된 토큰 없음" : $"저장된 토큰: {masked}";
        BtnCheck.IsEnabled = masked is not null;
        BtnDelete.IsEnabled = masked is not null;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;

        var isSaved = _store.Save(PwdToken.Password);
        if (isSaved) PwdToken.Clear();
        TxtState.Text = isSaved
            ? "저장했습니다. [연결 확인]을 눌러 주세요."
            : "저장하지 못했습니다. 공백 없는 토큰 전체를 붙여넣었는지 확인해 주세요.";
        ShowSaved();
    }

    private async void OnCheckClick(object sender, RoutedEventArgs e)
    {
        if (_client is null) return;

        TxtState.Text = "확인 중...";
        try
        {
            await _client.CheckAsync();
            TxtState.Text = "연결됨";
        }
        catch (TickTickException ex)
        {
            TxtState.Text = ex.Message;
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (_store is null) return;

        TxtState.Text = _store.Delete() ? "토큰을 삭제했습니다." : "토큰 파일을 지우지 못했습니다.";
        ShowSaved();
    }
}

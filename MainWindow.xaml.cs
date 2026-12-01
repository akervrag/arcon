using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Arcon.ViewModels;

namespace Arcon;

public partial class MainWindow : Window
{
    private const double DragThreshold = 4;

    private readonly MainViewModel _vm;
    private Point _orbDownPos;
    private bool _orbDown;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;

        var area = SystemParameters.WorkArea;
        Left = area.Right - 360 - 16;
        Top = area.Top + 16;

        // при сворачивании и разворачивании правый край остаётся на месте
        SizeChanged += (_, e) =>
        {
            if (e.PreviousSize.Width > 0 && e.WidthChanged)
                Left = Math.Max(SystemParameters.VirtualScreenLeft, Left + e.PreviousSize.Width - e.NewSize.Width);
        };

        TitleBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) TryDragMove();
        };

        Orb.MouseLeftButtonDown += Orb_MouseLeftButtonDown;
        Orb.MouseMove += Orb_MouseMove;
        Orb.MouseLeftButtonUp += Orb_MouseLeftButtonUp;

        viewModel.RequestClose += Close;
        Closing += OnClosing;
        Loaded += async (_, _) => await viewModel.InitializeAsync();
    }

    // Короткий клик по кнопке запускает разрыв, с движением мыши окно перетаскивается.
    private void Orb_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _orbDownPos = e.GetPosition(this);
        _orbDown = true;
        Orb.CaptureMouse();
    }

    private void Orb_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_orbDown || e.LeftButton != MouseButtonState.Pressed) return;

        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _orbDownPos.X) > DragThreshold || Math.Abs(p.Y - _orbDownPos.Y) > DragThreshold)
        {
            _orbDown = false;
            Orb.ReleaseMouseCapture();
            TryDragMove();
        }
    }

    private void Orb_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_orbDown) return;
        _orbDown = false;
        Orb.ReleaseMouseCapture();

        if (_vm.PulseCommand.CanExecute(null))
            _vm.PulseCommand.Execute(null);
    }

    private void TryDragMove()
    {
        try { DragMove(); }
        catch (InvalidOperationException) { }
    }

    // во время разрыва закрывать нельзя, иначе правила могут остаться
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_vm.IsPulsing) e.Cancel = true;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Expand_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.IsCollapsed) _vm.ToggleCollapseCommand.Execute(null);
    }
}

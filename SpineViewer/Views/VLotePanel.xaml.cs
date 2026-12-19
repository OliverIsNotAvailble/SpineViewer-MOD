using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Spine.Exporters;
using SpineViewer.Models;
using SpineViewer.Services;
using SpineViewer.ViewModels.MainWindow;

namespace SpineViewer.Views;

/// <summary>
/// Interactive batch queue embedded in MainWindow's third left-hand tab.
/// Keeps SFML preview and canvas controls in the existing main viewport.
/// </summary>
public partial class VLotePanel : UserControl
{
    private MainWindowViewModel? _vm;
    private VLoteQueue? _queue;
    private SpineObjectModel? _active;
    private CancellationTokenSource? _cancel;
    private bool _busy;
    private bool _batchCanvasActive;
    private uint _baseCanvasWidth;
    private uint _baseCanvasHeight;

    public event Action<string>? ProgressChanged;

    public VLotePanel()
    {
        InitializeComponent();
        Format.ItemsSource = Enum.GetValues<FFmpegVideoExporter.VideoFormat>();
        Format.SelectedItem = FFmpegVideoExporter.VideoFormat.Mp4;
    }

    public void SetContext(MainWindowViewModel vm)
    {
        _vm = vm;

        // Bind to the SAME ViewModel used by Base > Render and Skins.
        // Changes made in either tab are instantly reflected in the
        // live model and included when GetSpineObject() copies it for FFmpeg.
        PmaToggle.SetBinding(ToggleButton.IsCheckedProperty,
            new Binding(nameof(SpineObjectTabViewModel.UsePma))
            {
                Source = vm.SpineObjectTabViewModel,
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
        SkinsList.ItemsSource = vm.SpineObjectTabViewModel.Skins;

        // Reuse the exact same track 0 view model as the Base > Animation
        // ComboBox. Changes from either tab update the same SpineObjectModel.
        var animationVm = vm.SpineObjectTabViewModel;
        AnimationCombo.SetBinding(ItemsControl.ItemsSourceProperty,
            new Binding("AnimationTracks[0].AnimationNames")
            {
                Source = animationVm,
                Mode = BindingMode.OneWay
            });
        AnimationCombo.SetBinding(Selector.SelectedItemProperty,
            new Binding("AnimationTracks[0].AnimationName")
            {
                Source = animationVm,
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
        UpdateModelControls();
    }

    private void AllSkins_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _vm is null || _active is null) return;
        foreach (var skin in _vm.SpineObjectTabViewModel.Skins)
            skin.Status = true;
    }

    private void NoSkins_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _vm is null || _active is null) return;
        foreach (var skin in _vm.SpineObjectTabViewModel.Skins)
            skin.Status = false;
    }

    private void UpdateModelControls()
    {
        var enabled = !_busy && _active is not null;
        PmaToggle.IsEnabled = enabled;
        SkinsList.IsEnabled = enabled;
        AllSkinsButton.IsEnabled = enabled;
        NoSkinsButton.IsEnabled = enabled;
        AnimationCombo.IsEnabled = enabled &&
            _vm?.SpineObjectTabViewModel.AnimationTracks.Count > 0;
        ModelSettingsGroup.IsEnabled = enabled;
    }

    /// <summary>
    /// The Base canvas size is restored whenever VLote is left. This prevents
    /// the output preset (720x720, etc.) from overwriting general preferences.
    /// </summary>
    public (uint Width, uint Height)? BaseCanvasResolution =>
        _batchCanvasActive ? (_baseCanvasWidth, _baseCanvasHeight) : null;

    public void ActivateCanvas()
    {
        if (_vm is null || _batchCanvasActive) return;
        var renderer = _vm.SFMLRendererViewModel;
        _baseCanvasWidth = renderer.ResolutionX;
        _baseCanvasHeight = renderer.ResolutionY;
        _batchCanvasActive = true;
        ApplyCanvasSize();
    }

    public void DeactivateCanvas()
    {
        if (!_batchCanvasActive) return;
        _batchCanvasActive = false;
        if (_vm is not null && _baseCanvasWidth > 0 && _baseCanvasHeight > 0)
            _vm.SFMLRendererViewModel.SetResolution(
                _baseCanvasWidth, _baseCanvasHeight);
    }

    private void CanvasDimension_Changed(object sender, TextChangedEventArgs e)
    {
        // TextChanged may occur during InitializeComponent before the controls
        // are fully initialized. Do not touch the general canvas in that case.
        if (!_batchCanvasActive || _busy || OutputWidth is null || OutputHeight is null)
            return;
        ApplyCanvasSize();
    }

    private void ApplyCanvasSize()
    {
        if (_vm is null || !_batchCanvasActive) return;
        if (uint.TryParse(OutputWidth.Text.Trim(), out var width) &&
            uint.TryParse(OutputHeight.Text.Trim(), out var height) &&
            width >= 64 && width <= 4096 && height >= 64 && height <= 4096)
        {
            var renderer = _vm.SFMLRendererViewModel;
            // SetResolution updates both logical SFML view dimensions AND the
            // native preview's aspect ratio, not merely exporter.Width/Height.
            renderer.SetResolution(width, height);
            PreviewResolution.Text = $"Preview: {width} × {height} px";
            PreviewResolution.Foreground = System.Windows.Media.Brushes.LightSkyBlue;
        }
        else
        {
            PreviewResolution.Text = "Resolução inválida (64–4096 px).";
            PreviewResolution.Foreground = System.Windows.Media.Brushes.Orange;
        }
    }

    public string ProgressText => _queue is null
        ? "VLote 0.3 — selecione a pasta raiz"
        : $"VLote — {_queue.Progress}  |  " +
          (_queue.Current is null ? "Fila concluída" : _queue.Current.Name);

    private void Publish(string? detail = null)
    {
        if (detail is not null) Detail.Text = detail;
        Counter.Text = _queue?.Progress ?? "0/0";
        ProgressChanged?.Invoke(ProgressText + (detail is null ? "" : $"  |  {detail}"));
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (DialogService.ShowOpenFolderDialog(out var path) && path is not null)
        {
            RootPath.Text = path;
            Scan();
        }
    }

    private void Scan_Click(object sender, RoutedEventArgs e) => Scan();

    private void Scan()
    {
        if (_busy || _vm is null) return;
        try
        {
            if (_vm.SpineObjects.Count > 0)
            {
                var choice = MessageBox.Show(
                    "VLote vai descarregar os modelos já abertos para mostrar apenas o próximo arquivo. Continuar?",
                    "VLote 0.3", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (choice != MessageBoxResult.Yes) return;
            }
            UnloadModels(true);
            _queue = new VLoteQueue(RootPath.Text.Trim().Trim('"'));
            if (_queue.Total == 0)
                Publish("Nenhum .skel/.skel.bytes ou .json com atlas encontrado nas subpastas. " +
                        "Os arquivos diretamente na raiz não são movidos; coloque-os em uma subpasta.");
            else
                LoadNext();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "VLote: erro ao procurar arquivos",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Publish("Falha na leitura da pasta.");
        }
    }

    private void UnloadModels(bool all)
    {
        if (_vm is null) return;
        var models = all
            ? _vm.SpineObjects.ToArray()
            : _active is null ? [] : new[] { _active };
        if (models.Length == 0) return;

        _vm.SFMLRendererViewModel.StopRender();
        try
        {
            foreach (var model in models)
            {
                lock (_vm.SpineObjects.Lock)
                    _vm.SpineObjects.Remove(model);
                model.Dispose();
            }
            _vm.SpineObjectTabViewModel.SelectedObjects = [];
        }
        finally
        {
            _vm.SFMLRendererViewModel.StartRender();
            _active = null;
            UpdateModelControls();
        }
    }

    private void LoadNext()
    {
        if (_vm is null || _queue is null) return;
        UnloadModels(false);
        CurrentName.Text = _queue.Current is null
            ? "Fila concluída ✔" : _queue.Current.Name;
        CurrentPath.Text = _queue.Current?.SkelPath ?? "";
        ExportButton.IsEnabled = NullButton.IsEnabled = HoldButton.IsEnabled = _queue.Current is not null;
        if (_queue.Current is null)
        {
            Publish("Terminado. Os assets foram classificados em _Done, _Null e _Hold; exports ficam em _EXT.");
            return;
        }

        try
        {
            _vm.SpineObjectListViewModel.AddSpineObjectFromFileList(
                new[] { _queue.Current.SkelPath });
            lock (_vm.SpineObjects.Lock)
                _active = _vm.SpineObjects.FirstOrDefault(m =>
                    string.Equals(m.SkelPath, _queue.Current.SkelPath,
                                  StringComparison.OrdinalIgnoreCase));

            ApplyCanvasSize();
            Publish(_active is null
                ? "Não foi possível abrir o modelo. Verifique o atlas; use HOLD para analisar depois ou NULL para descartar."
                : "Preview carregado. Resolução, animação, zoom e skins podem ser ajustados aqui.");
            ExportButton.IsEnabled = _active is not null;
            // Explicitly select one model to populate the existing Skin and
            // PMA properties, even if the WPF ListView selection event is
            // delayed until the next UI layout pass.
            _vm.SpineObjectTabViewModel.SelectedObjects = _active is null
                ? [] : new[] { _active };
        }
        catch (Exception ex)
        {
            _active = null;
            ExportButton.IsEnabled = false;
            Publish($"Falha ao carregar: {ex.Message}. Use HOLD para preservar ou NULL para avançar.");
        }
        UpdateModelControls();
    }

    private VLoteExportOptions Options()
    {
        static uint ParseUInt(TextBox text, uint min, uint max, string field)
        {
            if (!uint.TryParse(text.Text.Trim(), out var value) ||
                value < min || value > max)
                throw new ArgumentException($"{field}: use um valor de {min} a {max}.");
            return value;
        }
        static int ParseInt(TextBox text, int min, int max, string field)
        {
            if (!int.TryParse(text.Text.Trim(), out var value) ||
                value < min || value > max)
                throw new ArgumentException($"{field}: use um valor de {min} a {max}.");
            return value;
        }
        if (!float.TryParse(SpeedText.Text.Trim().Replace(',', '.'),
            NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) ||
            speed <= 0 || speed > 100)
            throw new ArgumentException("Velocidade deve estar entre 0.001 e 100.");

        return new VLoteExportOptions
        {
            Width = ParseUInt(OutputWidth, 64, 4096, "Largura"),
            Height = ParseUInt(OutputHeight, 64, 4096, "Altura"),
            Fps = ParseUInt(FramesPerSecond, 1, 120, "FPS"),
            Crf = ParseInt(CrfText, 0, 63, "CRF"),
            Quality = ParseInt(QualityText, 0, 100, "Qualidade"),
            Speed = speed,
            Format = (FFmpegVideoExporter.VideoFormat)Format.SelectedItem!,
            AllAnimations = AllAnimations.IsChecked == true,
            Transparent = Transparent.IsChecked == true,
            // Snapshot the exact solid color shown in the preview. The
            // exporter runs on a background thread; never re-read the UI
            // after EXPORT was clicked.
            BackgroundColor = _vm?.SFMLRendererViewModel.BackgroundColor
                ?? System.Windows.Media.Color.FromRgb(105, 105, 105),
            AutoFit = AutoFit.IsChecked == true,
            KeepLast = KeepLast.IsChecked == true,
            Loop = Loop.IsChecked == true,
            Lossless = Lossless.IsChecked == true,
            DisableTrackLoop = DisableTrackLoop.IsChecked == true
        };
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ExportButton.IsEnabled = !busy && _active is not null;
        NullButton.IsEnabled = !busy && _queue?.Current is not null;
        HoldButton.IsEnabled = !busy && _queue?.Current is not null;
        CancelButton.IsEnabled = busy;
        RootPath.IsEnabled = !busy;
        OutputWidth.IsEnabled = !busy;
        OutputHeight.IsEnabled = !busy;
        PreviewSettingsGroup.IsEnabled = !busy;
        ExportSettingsGroup.IsEnabled = !busy;
        UpdateModelControls();
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _queue?.Current is not VLoteEntry entry ||
            _vm is null || _active is null) return;

        VLoteExportOptions options;
        try { options = Options(); }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "VLote: configuração inválida",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var model = _active;
        var currentQueue = _queue;
        var exporter = _vm.SpineObjectListViewModel.FFmpegVideoExporterViewModel;
        string? stage = null;
        _cancel = new CancellationTokenSource();
        SetBusy(true);
        try
        {
            // Export to _EXT/.vlote-stage-... first. On success publish
            // atomically to _EXT/<group>/<skel>, with no overwrite.
            stage = currentQueue.CreateExportStage();
            var progress = new Progress<string>(text => Publish(text));
            Publish("Exportando para _EXT... Os arquivos Spine NÃO foram movidos.");
            var stagingPath = stage;
            await Task.Run(() => exporter.ExportVLote(model, stagingPath, options,
                message => ((IProgress<string>)progress).Report(message), _cancel.Token));
            _cancel.Token.ThrowIfCancellationRequested();

            var exportedTo = currentQueue.PublishExport(entry, stage);
            stage = null;

            // Release open textures/atlas handles BEFORE moving their folder.
            UnloadModels(false);
            var moved = currentQueue.Complete(entry, VLoteDecision.OK);
            Publish($"Exportado em {exportedTo} | {moved}");
            LoadNext();
        }
        catch (OperationCanceledException)
        {
            Publish("Exportação cancelada. O modelo permanece na fila e no local original.");
        }
        catch (Exception ex)
        {
            Publish($"FALHA: {ex.Message}. Nada foi movido. Corrija ou use NULL.");
            MessageBox.Show(ex.Message, "VLote: export falhou (arquivos preservados)",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            // Only our own temporary stage is discarded. Completed exports
            // under _EXT are never removed, including when moving fails.
            try { currentQueue.DiscardExportStage(stage); }
            catch (Exception ex) { Publish($"Aviso: limpeza temporária falhou: {ex.Message}"); }
            _cancel?.Dispose();
            _cancel = null;
            SetBusy(false);
        }
    }

    private void Hold_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _queue?.Current is not VLoteEntry entry) return;
        try
        {
            // Release file handles, but never export or alter HOLD assets.
            UnloadModels(false);
            var moved = _queue.Complete(entry, VLoteDecision.Hold);
            Publish("HOLD — preservar para análise/exportação futura. " + moved);
            LoadNext();
        }
        catch (Exception ex)
        {
            Publish("HOLD falhou. Os arquivos originais foram preservados.");
            MessageBox.Show(ex.Message, "VLote: falha ao mover para HOLD",
                MessageBoxButton.OK, MessageBoxImage.Error);
            LoadNext();
        }
    }

    private void Null_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _queue?.Current is not VLoteEntry entry) return;
        try
        {
            UnloadModels(false);
            var moved = _queue.Complete(entry, VLoteDecision.Null);
            Publish(moved);
            LoadNext();
        }
        catch (Exception ex)
        {
            Publish("Não foi possível mover. Os arquivos originais permanecem na raiz.");
            MessageBox.Show(ex.Message, "VLote: falha ao classificar",
                MessageBoxButton.OK, MessageBoxImage.Error);
            LoadNext();
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
        => _cancel?.Cancel();
}

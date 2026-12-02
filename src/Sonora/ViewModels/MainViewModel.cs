using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sonora.Audio;
using Sonora.Models;
using Sonora.Services;

namespace Sonora.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly DeviceService _deviceService = new();
    private readonly SourceDetector _sourceDetector = new();
    private readonly AudioEngine _engine = new();
    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer _autoTimer;
    private readonly DispatcherTimer _deviceTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly List<AudioDeviceInfo> _allDevices = new();
    private readonly object _toastLock = new();

    private Window? _window;
    private bool _initializing = true;
    private bool _suppressPresetSync;
    private bool _restarting;
    private bool _takeoverActive;
    private bool _disposed;
    private string? _previousDefaultId;
    private string? _lastAutoSourceKey;
    private string? _lastAppliedRuleId;
    private string? _appliedPresetId;
    private bool _suppressSourceOption;
    private DateTime _lastDeviceRefresh = DateTime.MinValue;
    private DateTime _lastTakeoverCheck = DateTime.MinValue;
    private DateTime _lastTakeoverToast = DateTime.MinValue;
    private int _meterTickCounter;

    public AppSettings Settings => _settingsService.Settings;
    public ObservableCollection<Preset> Presets { get; } = new();
    public ObservableCollection<Rule> Rules { get; } = new();
    public ObservableCollection<BandViewModel> Bands { get; } = new();
    public ObservableCollection<AudioDeviceInfo> InputDevices { get; } = new();
    public ObservableCollection<AudioDeviceInfo> OutputDevices { get; } = new();
    public ObservableCollection<SourceInfo> ActiveSources { get; } = new();
    public ObservableCollection<SourceInfo> RecentSources { get; } = new();
    public ObservableCollection<ToastMessage> Toasts { get; } = new();
    public ObservableCollection<NavItem> NavItems { get; } = new();
    public ObservableCollection<RuleOption> RuleOutputChoices { get; } = new();
    public ObservableCollection<SourceOption> RuleSourceOptions { get; } = new();

    [ObservableProperty] private int _selectedNavIndex;
    [ObservableProperty] private AudioDeviceInfo? _selectedInput;
    [ObservableProperty] private AudioDeviceInfo? _selectedOutput;
    [ObservableProperty] private Preset? _selectedPreset;
    [ObservableProperty] private SourceInfo? _currentSource;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _isBypassed;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _autoSwitchEnabled = true;
    [ObservableProperty] private bool _takeoverEnabled = true;
    [ObservableProperty] private bool _keepTakeoverEnabled;
    [ObservableProperty] private bool _autoSwitchOutputEnabled;
    [ObservableProperty] private bool _minimizeToTray = true;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _startMinimized;
    [ObservableProperty] private string _startupStatusText = "";
    [ObservableProperty] private bool _showToast = true;
    [ObservableProperty] private string _statusText = "待机";
    [ObservableProperty] private string _statusDetail = "点击电源开始处理";
    [ObservableProperty] private string _inputFormatText = "—";
    [ObservableProperty] private string _outputFormatText = "—";
    [ObservableProperty] private string _latencyText = "—";
    [ObservableProperty] private string _fillText = "—";
    [ObservableProperty] private double _masterVolumePercent = 100;
    [ObservableProperty] private double _peakL;
    [ObservableProperty] private double _peakR;
    [ObservableProperty] private float[] _spectrum = new float[56];
    [ObservableProperty] private string _detectedSourceName = "未检测到播放源";
    [ObservableProperty] private string _detectedSourceTitle = "播放任意音频以自动识别来源";
    [ObservableProperty] private ImageSource? _detectedSourceIcon;
    [ObservableProperty] private string _detectedOutputName = "未选择输出";
    [ObservableProperty] private string _detectedComboText = "等待音频";
    [ObservableProperty] private string _activePresetName = "平直";
    [ObservableProperty] private string _activePresetTag = "FLAT";
    [ObservableProperty] private bool _isManualOverride;
    [ObservableProperty] private string _defaultOutputText = "—";
    [ObservableProperty] private string _takeoverStateText = "未接管系统输出";
    [ObservableProperty] private int _bufferModeIndex = 1;
    [ObservableProperty] private bool _isAddingRule;
    [ObservableProperty] private string _ruleSourceKey = "*";
    [ObservableProperty] private string _ruleSourceLabel = "任意应用";
    [ObservableProperty] private SourceOption? _selectedRuleSourceOption;
    [ObservableProperty] private RuleOption? _selectedRuleOutput;
    [ObservableProperty] private Preset? _selectedRulePreset;
    [ObservableProperty] private string? _editingRuleId;
    [ObservableProperty] private string _versionText = "v1.0.0";
    [ObservableProperty] private bool _canStart;
    [ObservableProperty] private string _engineStateText = "待机";
    [ObservableProperty] private string _autoSwitchSummary = "按来源与输出自动匹配预设";
    [ObservableProperty] private int _activeSourceCount;
    [ObservableProperty] private bool _isPresetDialogOpen;
    [ObservableProperty] private string _presetDialogTitle = "保存为自定义预设";
    [ObservableProperty] private string _presetNameInput = "";
    [ObservableProperty] private bool _isRenameMode;
    [ObservableProperty] private string _presetKindText = "内置";
    [ObservableProperty] private bool _isSelectedPresetBuiltin = true;
    [ObservableProperty] private ToastMessage? _latestToast;
    [ObservableProperty] private string _theme = "dark";

    public bool IsEditingRule => !string.IsNullOrEmpty(EditingRuleId);
    public string RuleDialogTitle => IsEditingRule ? "编辑自动切换规则" : "添加自动切换规则";
    public string PowerButtonText => IsRunning ? "停止处理" : "开始处理";
    public string PeakLText => (PeakL * 100).ToString("0");
    public string PeakRText => (PeakR * 100).ToString("0");
    public string MasterVolumeText => $"{MasterVolumePercent:0}%";
    public string BufferModeText => BufferModeIndex switch { 0 => "低延迟", 2 => "稳定优先", _ => "平衡" };
    public string SelectedInputText => SelectedInput?.DisplayName ?? "未选择";
    public string SelectedOutputText => SelectedOutput?.DisplayName ?? "未选择";
    public string CurrentSourceText => CurrentSource?.DisplayName ?? "等待播放";
    public string CurrentSourceTitleText => CurrentSource?.Title ?? "播放任意音频以识别来源";
    public string ComboSourceText => CurrentSource?.DisplayName ?? "等待播放";
    public string ComboOutputText => SelectedOutput?.DisplayName ?? "未选择输出";
    public string ActiveRuleText => _lastAppliedRuleId == null ? "未匹配规则" : "自动规则已生效";
    public string AutoBadgeText => AutoSwitchEnabled ? "AUTO" : "MANUAL";
    public string TakeoverBadgeText => _takeoverActive ? "已接管" : "未接管";
    public bool IsLightTheme
    {
        get => string.Equals(Theme, "light", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value == IsLightTheme) return;
            Theme = value ? "light" : "dark";
        }
    }

    public string ThemeGlyph => IsLightTheme ? "☾" : "☀";
    public string ThemeName => IsLightTheme ? "浅色" : "深色";
    public string DataPathText => SettingsService.DataDirectory;
    public string LogPathText => Log.LogDirectory;

    public MainViewModel(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _settingsService.Load();
        var s = Settings;

        AutoSwitchEnabled = s.AutoSwitch;
        TakeoverEnabled = s.Takeover;
        KeepTakeoverEnabled = s.KeepTakeover;
        AutoSwitchOutputEnabled = s.AutoSwitchOutput;
        MinimizeToTray = s.MinimizeToTray;
        StartMinimized = s.StartMinimized;
        StartWithWindows = s.StartWithWindows;
        RefreshStartupStatus();
        ShowToast = s.ShowToast;
        BufferModeIndex = Math.Clamp(s.BufferMode, 0, 2);
        MasterVolumePercent = Math.Clamp(s.MasterVolume * 100, 0, 150);
        IsBypassed = s.Bypass;
        Theme = s.Theme;

        foreach (var preset in s.Presets) Presets.Add(preset);
        foreach (var rule in s.Rules) Rules.Add(rule);

        for (var i = 0; i < EqBandDefinition.All.Length; i++)
        {
            var def = EqBandDefinition.All[i];
            var band = new BandViewModel
            {
                Index = i,
                Label = def.Label,
                Frequency = def.Frequency,
                Q = def.Q,
            };
            band.GainChanged += OnBandGainChanged;
            Bands.Add(band);
        }

        NavItems.Add(new NavItem
        {
            Key = "mixer",
            Label = "调音台",
            Subtitle = "MIXER",
            Icon = Geometry.Parse("M4,6 L20,6 M4,12 L20,12 M4,18 L20,18 M8,3 L8,9 M15,9 L15,15 M10,15 L10,21"),
        });
        NavItems.Add(new NavItem
        {
            Key = "auto",
            Label = "自动切换",
            Subtitle = "AUTO SCENE",
            Icon = Geometry.Parse("M4,7 L14,7 M18,7 L20,7 M4,17 L6,17 M10,17 L20,17 M16,4 L16,10 M8,14 L8,20"),
        });
        NavItems.Add(new NavItem
        {
            Key = "devices",
            Label = "音频设备",
            Subtitle = "ROUTING",
            Icon = Geometry.Parse("M4,9 L8,9 L13,5 L13,19 L8,15 L4,15 Z M17,8 A5,5 0 0 1 17,16"),
        });
        NavItems.Add(new NavItem
        {
            Key = "settings",
            Label = "偏好设置",
            Subtitle = "SETTINGS",
            Icon = Geometry.Parse("M12,8 A4,4 0 1 0 12,16 A4,4 0 1 0 12,8 M12,2 L12,5 M12,19 L12,22 M2,12 L5,12 M19,12 L22,12 M5,5 L7,7 M17,17 L19,19 M19,5 L17,7 M7,17 L5,19"),
        });

        InitializeSourceOptions();

        _meterTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _meterTimer.Tick += (_, _) => MeterTick();
        _autoTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(600) };
        _autoTimer.Tick += (_, _) => AutoTick();
        _deviceTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(4) };
        _deviceTimer.Tick += (_, _) => DeviceTick();
        _saveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(900) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); _settingsService.Save(); };

        _engine.Faulted += OnEngineFaulted;
    }

    public void AttachWindow(Window window) => _window = window;

    public bool SelectOutputByName(string name)
    {
        var device = OutputDevices.FirstOrDefault(d =>
            d.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase) ||
            d.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
        if (device == null) return false;
        SelectedOutput = device;
        return true;
    }

    public void SelectPage(string key)
    {
        var index = NavItems.ToList().FindIndex(n => string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) SelectedNavIndex = index;
    }

    public void Initialize()
    {
        _initializing = true;
        RefreshDevices(true);
        _settingsService.SeedComboRules(OutputDevices);
        ReloadRules();

        var preset = Settings.FindPreset(Settings.LastPresetId) ?? Presets.FirstOrDefault();
        if (preset != null) ApplyPreset(preset, manual: false, silent: true);

        RecoverCrashedTakeover();

        _initializing = false;
        UpdateStatus();
        _meterTimer.Start();
        _autoTimer.Start();
        _deviceTimer.Start();
    }

    private void RecoverCrashedTakeover()
    {
        if (!Settings.WasTakeoverActive) return;
        var current = PolicyConfig.GetDefaultDeviceId();
        var restore = Settings.LastDefaultDeviceId;
        if (string.IsNullOrEmpty(restore) || restore == Settings.InputDeviceId)
            restore = SelectedOutput?.Id;
        if (current != null && current == Settings.InputDeviceId && !string.IsNullOrEmpty(restore))
        {
            if (PolicyConfig.SetDefaultDevice(restore))
                Log.Info("检测到上次异常退出，已恢复系统默认输出");
        }
        Settings.WasTakeoverActive = false;
        QueueSave();
    }

    private void RefreshDevices(bool initial = false, IReadOnlyList<AudioDeviceInfo>? snapshot = null)
    {
        var inputId = SelectedInput?.Id ?? Settings.InputDeviceId;
        var outputId = SelectedOutput?.Id ?? Settings.OutputDeviceId;

        var devices = snapshot?.ToList() ?? _deviceService.GetRenderDevices();
        _allDevices.Clear();
        _allDevices.AddRange(devices);

        InputDevices.Clear();
        foreach (var d in devices.Where(d => d.IsInputCandidate)) InputDevices.Add(d);

        OutputDevices.Clear();
        foreach (var d in devices.Where(d => d.IsOutputCandidate)) OutputDevices.Add(d);

        RuleOutputChoices.Clear();
        RuleOutputChoices.Add(new RuleOption { Id = "*", Label = "任意输出", IsAny = true });
        foreach (var d in OutputDevices) RuleOutputChoices.Add(new RuleOption { Id = d.Id, Label = d.DisplayName });

        var previousInit = _initializing;
        _initializing = true;
        var newInput = InputDevices.FirstOrDefault(d => d.Id == inputId) ?? _deviceService.FindBestInput(devices);
        var newOutput = OutputDevices.FirstOrDefault(d => d.Id == outputId) ?? _deviceService.FindBestOutput(devices, Settings.OutputDeviceId);
        if (newInput?.Id != SelectedInput?.Id) SelectedInput = newInput;
        else if (newInput != null && SelectedInput != null) SelectedInput.IsDefault = newInput.IsDefault;
        if (newOutput?.Id != SelectedOutput?.Id) SelectedOutput = newOutput;
        else if (newOutput != null && SelectedOutput != null) SelectedOutput.IsDefault = newOutput.IsDefault;
        _initializing = previousInit;

        if (SelectedInput != null)
        {
            Settings.InputDeviceId = SelectedInput.Id;
            _sourceDetector.SetDevice(SelectedInput.Id);
        }
        if (SelectedOutput != null) Settings.OutputDeviceId = SelectedOutput.Id;

        DefaultOutputText = PolicyConfig.GetDefaultDeviceName() ?? "—";
        DetectedOutputName = SelectedOutput?.DisplayName ?? "未选择输出";

        if (initial)
        {
            _settingsService.SeedRulesIfEmpty(OutputDevices);
            ReloadRules();
        }

        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(SelectedInputText));
        OnPropertyChanged(nameof(SelectedOutputText));
        UpdateStatus();
    }

    private void ReloadRules()
    {
        Rules.Clear();
        foreach (var rule in Settings.Rules
                     .OrderByDescending(r => (r.SourceKey != "*" ? 2 : 0) + (r.OutputId != "*" ? 1 : 0))
                     .ThenBy(r => r.SourceLabel)
                     .ThenBy(r => r.OutputLabel))
        {
            if (string.IsNullOrEmpty(rule.PresetName))
                rule.PresetName = Settings.FindPreset(rule.PresetId)?.Name ?? "—";
            Rules.Add(rule);
        }
    }

    private bool _devicePolling;

    private async void DeviceTick()
    {
        if (_disposed || _restarting || _devicePolling) return;
        _devicePolling = true;
        try
        {
            EnsureTakeover();

            var devices = await Task.Run(() =>
            {
                using var service = new DeviceService();
                return service.GetRenderDevices();
            });

            if (_disposed) return;
            ApplyDeviceSnapshot(devices);
        }
        catch (Exception ex)
        {
            Log.Warn("刷新设备失败: " + ex.Message);
        }
        finally
        {
            _devicePolling = false;
        }
    }

    private void ApplyDeviceSnapshot(List<AudioDeviceInfo> devices)
    {
        var oldIds = _allDevices.Select(d => d.Id).OrderBy(x => x).ToList();
        var newIds = devices.Select(d => d.Id).OrderBy(x => x).ToList();
        if (oldIds.SequenceEqual(newIds))
        {
            DefaultOutputText = PolicyConfig.GetDefaultDeviceName() ?? "—";
            return;
        }

        var added = devices.Where(d => _allDevices.All(o => o.Id != d.Id)).ToList();
        var removedSelected = SelectedOutput != null && devices.All(d => d.Id != SelectedOutput.Id);

        RefreshDevices(false, devices);

        if (AutoSwitchOutputEnabled)
        {
            var headphone = added.FirstOrDefault(d => d.IsOutputCandidate && d.Kind == DeviceKind.Headphone);
            if (headphone != null)
            {
                SelectedOutput = OutputDevices.FirstOrDefault(d => d.Id == headphone.Id) ?? SelectedOutput;
                AddToast("输出已切换", $"检测到耳机 {headphone.DisplayName}", "#34D399");
                return;
            }
        }

        if (removedSelected)
        {
            var fallback = _deviceService.FindBestOutput(OutputDevices, Settings.OutputDeviceId);
            if (fallback != null)
            {
                SelectedOutput = OutputDevices.FirstOrDefault(d => d.Id == fallback.Id);
                AddToast("输出设备已断开", $"已切换到 {fallback.DisplayName}", "#FBBF24");
            }
        }
    }

    private void EnsureTakeover()
    {
        if (!IsRunning || !_takeoverActive || SelectedInput == null) return;
        if ((DateTime.Now - _lastTakeoverCheck).TotalSeconds < 3) return;
        _lastTakeoverCheck = DateTime.Now;

        var current = PolicyConfig.GetDefaultDeviceId();
        if (current == SelectedInput.Id) return;

        if (KeepTakeoverEnabled)
        {
            if (_deviceService.SetDefault(SelectedInput.Id))
            {
                Log.Info("系统默认输出被外部更改，已重新接管到 " + SelectedInput.DisplayName);
                if ((DateTime.Now - _lastTakeoverToast).TotalSeconds > 30)
                {
                    _lastTakeoverToast = DateTime.Now;
                    AddToast("已重新接管系统输出", "默认输出被更改，已自动切回虚拟声卡", "#FBBF24");
                }
            }
            return;
        }

        // The user changed the Windows default output on purpose. Do not fight it:
        // stop processing, keep their choice, and let them restart when ready.
        Log.Info("系统默认输出被外部更改，停止处理并保留用户选择");
        _takeoverActive = false;
        Settings.WasTakeoverActive = false;
        _settingsService.Save();
        StopEngine(false);
        AddToast("系统输出已更改", "处理已暂停，已保留你选择的输出设备。点击电源可重新接管。", "#FBBF24");
    }

    private void MeterTick()
    {
        if (IsRunning)
        {
            _meterTickCounter++;
            PeakL = Math.Clamp(_engine.PeakL, 0, 1);
            PeakR = Math.Clamp(_engine.PeakR, 0, 1);
            Spectrum = _engine.GetSpectrum(56);
            if ((_meterTickCounter % 10) == 0)
                _engine.SyncVolumeFromInput();
            LatencyText = $"{_engine.LatencyMs:0} ms";
            FillText = $"{_engine.FillMs:0} ms";
            InputFormatText = _engine.InputFormatText;
            OutputFormatText = _engine.OutputFormatText;
            OnPropertyChanged(nameof(PeakLText));
            OnPropertyChanged(nameof(PeakRText));
        }
        else
        {
            PeakL *= 0.82;
            PeakR *= 0.82;
            if (PeakL < 0.002) PeakL = 0;
            if (PeakR < 0.002) PeakR = 0;
        }
    }

    private void AutoTick()
    {
        if (_disposed) return;

        var active = _sourceDetector.Poll();
        ActiveSourceCount = active.Count;

        var activeKeys = active.Select(s => s.Key).ToList();
        var currentKeys = ActiveSources.Select(s => s.Key).ToList();
        if (!activeKeys.SequenceEqual(currentKeys))
        {
            ActiveSources.Clear();
            foreach (var s in active) ActiveSources.Add(s);
        }

        var recent = _sourceDetector.GetRecent();
        if (recent.Count != RecentSources.Count || recent.Select(s => s.Key).Except(RecentSources.Select(s => s.Key)).Any())
        {
            RecentSources.Clear();
            foreach (var s in recent) RecentSources.Add(s);
        }

        CurrentSource = active.FirstOrDefault();
        OnPropertyChanged(nameof(ComboSourceText));
        OnPropertyChanged(nameof(CurrentSourceText));
        OnPropertyChanged(nameof(CurrentSourceTitleText));
        DetectedSourceName = CurrentSource?.DisplayName ?? "未检测到播放源";
        DetectedSourceTitle = CurrentSource?.Title ?? "播放任意音频以自动识别来源";
        DetectedSourceIcon = CurrentSource?.Icon;
        DetectedOutputName = SelectedOutput?.DisplayName ?? "未选择输出";
        DetectedComboText = CurrentSource == null
            ? $"等待音频 · {SelectedOutput?.DisplayName ?? "未选择输出"}"
            : $"{CurrentSource.DisplayName}  ×  {SelectedOutput?.DisplayName ?? "未选择输出"}";

        if (!AutoSwitchEnabled || !IsRunning) return;

        var sourceKey = CurrentSource?.Key;
        if (!string.Equals(sourceKey, _lastAutoSourceKey, StringComparison.OrdinalIgnoreCase))
        {
            _lastAutoSourceKey = sourceKey;
            IsManualOverride = false;
            if (sourceKey != null) ApplyRuleForCurrent();
        }
    }

    private void ApplyRuleForCurrent(bool force = false)
    {
        if (!AutoSwitchEnabled) return;
        var sourceKey = CurrentSource?.Key ?? "*";
        var outputId = SelectedOutput?.Id ?? "*";
        var rule = ResolveRule(sourceKey, outputId);
        if (rule == null) return;
        var preset = Settings.FindPreset(rule.PresetId);
        if (preset == null) return;
        if (!force && SelectedPreset?.Id == preset.Id)
        {
            _lastAppliedRuleId = rule.Id;
            return;
        }

        ApplyPreset(preset, manual: false);
        if (_lastAppliedRuleId != rule.Id)
        {
            _lastAppliedRuleId = rule.Id;
            AddToast("自动切换", $"{rule.SourceLabel} × {rule.OutputLabel} → {preset.Name}", preset.Accent);
        }
        else
        {
            _lastAppliedRuleId = rule.Id;
        }
    }

    private Rule? ResolveRule(string sourceKey, string outputId)
    {
        Rule? best = null;
        var bestScore = -1;
        foreach (var rule in Rules.Where(r => r.Enabled))
        {
            if (rule.SourceKey != "*" && !string.Equals(rule.SourceKey, sourceKey, StringComparison.OrdinalIgnoreCase))
                continue;
            if (rule.OutputId != "*" && !string.Equals(rule.OutputId, outputId, StringComparison.OrdinalIgnoreCase))
                continue;

            var score = (rule.SourceKey == "*" ? 0 : 2) + (rule.OutputId == "*" ? 0 : 1);
            if (score > bestScore)
            {
                bestScore = score;
                best = rule;
            }
        }
        return best;
    }

    private void ApplyPreset(Preset preset, bool manual, bool silent = false)
    {
        _suppressPresetSync = true;
        SelectedPreset = preset;
        for (var i = 0; i < Bands.Count && i < preset.Gains.Length; i++)
            Bands[i].Gain = preset.Gains[i];
        _suppressPresetSync = false;

        ActivePresetName = preset.Name;
        ActivePresetTag = preset.Tag;
        PresetKindText = preset.Builtin ? "内置" : "自定义";
        IsSelectedPresetBuiltin = preset.Builtin;
        _appliedPresetId = preset.Id;
        Settings.LastPresetId = preset.Id;
        QueueSave();

        if (IsRunning) _engine.ApplyPreset(preset);

        if (manual)
        {
            IsManualOverride = true;
            _lastAppliedRuleId = null;
            if (!silent) AddToast("已切换预设", preset.Name, preset.Accent);
        }
    }

    private void OnBandGainChanged(object? sender, EventArgs e)
    {
        if (_suppressPresetSync || SelectedPreset == null || sender is not BandViewModel band) return;

        if (SelectedPreset.Builtin)
        {
            var custom = SelectedPreset.Clone();
            custom.Id = Guid.NewGuid().ToString("N");
            custom.Name = UniquePresetName(SelectedPreset.Name + " 自定义");
            custom.Builtin = false;
            custom.Tag = "CUSTOM";
            Presets.Add(custom);
            Settings.Presets.Add(custom);
            _suppressPresetSync = true;
            SelectedPreset = custom;
            ActivePresetName = custom.Name;
            ActivePresetTag = custom.Tag;
            PresetKindText = "自定义";
            IsSelectedPresetBuiltin = false;
            _suppressPresetSync = false;
            AddToast("已另存为自定义预设", custom.Name + " · 内置预设保持不变", "#34D399");
        }

        SelectedPreset.SetGain(band.Index, band.Gain);
        IsManualOverride = true;
        _lastAppliedRuleId = null;
        if (IsRunning) _engine.ApplyPreset(SelectedPreset);
        QueueSave();
    }

    private string UniquePresetName(string baseName)
    {
        var name = baseName;
        var index = 2;
        while (Presets.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} {index++}";
        return name;
    }

    partial void OnSelectedPresetChanged(Preset? value)
    {
        if (_suppressPresetSync || value == null || _initializing) return;
        if (string.Equals(value.Id, _appliedPresetId, StringComparison.Ordinal)) return;
        ApplyPreset(value, manual: true, silent: true);
    }

    partial void OnSelectedInputChanged(AudioDeviceInfo? value)
    {
        if (value == null) return;
        Settings.InputDeviceId = value.Id;
        _sourceDetector.SetDevice(value.Id);
        QueueSave();
        OnPropertyChanged(nameof(SelectedInputText));
        if (!_initializing && IsRunning && !_restarting) _ = RestartEngineAsync();
    }

    partial void OnSelectedOutputChanged(AudioDeviceInfo? value)
    {
        if (value == null) return;
        Settings.OutputDeviceId = value.Id;
        QueueSave();
        OnPropertyChanged(nameof(SelectedOutputText));
        OnPropertyChanged(nameof(ComboOutputText));
        DetectedOutputName = value.DisplayName;
        if (_initializing) return;
        if (IsRunning && !_restarting)
        {
            _ = RestartEngineAsync();
        }
        else if (AutoSwitchEnabled)
        {
            ApplyRuleForCurrent(force: true);
        }
    }

    partial void OnSelectedRuleOutputChanged(RuleOption? value) => OnPropertyChanged(nameof(RuleOutputLabel));
    partial void OnSelectedRulePresetChanged(Preset? value) => OnPropertyChanged(nameof(RulePresetName));
    partial void OnEditingRuleIdChanged(string? value)
    {
        OnPropertyChanged(nameof(IsEditingRule));
        OnPropertyChanged(nameof(RuleDialogTitle));
    }

    public string RuleOutputLabel => SelectedRuleOutput?.Label ?? "任意输出";
    public string RulePresetName => SelectedRulePreset?.Name ?? "未选择预设";

    partial void OnMasterVolumePercentChanged(double value)
    {
        Settings.MasterVolume = Math.Clamp(value / 100.0, 0, 1.5);
        if (IsRunning) _engine.SetMasterVolume(Settings.MasterVolume);
        OnPropertyChanged(nameof(MasterVolumeText));
        QueueSave();
    }

    partial void OnIsBypassedChanged(bool value)
    {
        Settings.Bypass = value;
        if (IsRunning) _engine.SetBypass(value);
        QueueSave();
        UpdateStatus();
    }

    partial void OnAutoSwitchEnabledChanged(bool value)
    {
        Settings.AutoSwitch = value;
        OnPropertyChanged(nameof(AutoBadgeText));
        if (value && IsRunning) ApplyRuleForCurrent(force: true);
        QueueSave();
    }

    partial void OnTakeoverEnabledChanged(bool value)
    {
        Settings.Takeover = value;
        QueueSave();
        if (!IsRunning) return;
        if (value && SelectedInput != null)
        {
            if (_deviceService.SetDefault(SelectedInput.Id))
            {
                _takeoverActive = true;
                Settings.WasTakeoverActive = true;
                _settingsService.Save();
                UpdateStatus();
            }
        }
        else if (!value)
        {
            if (IsRunning) StopEngine(false);
            RestoreSystemDefault();
        }
    }

    partial void OnKeepTakeoverEnabledChanged(bool value)
    {
        Settings.KeepTakeover = value;
        QueueSave();
    }

    partial void OnAutoSwitchOutputEnabledChanged(bool value)
    {
        Settings.AutoSwitchOutput = value;
        QueueSave();
    }

    partial void OnMinimizeToTrayChanged(bool value) { Settings.MinimizeToTray = value; QueueSave(); }
    partial void OnStartMinimizedChanged(bool value)
    {
        Settings.StartMinimized = value;
        if (StartWithWindows)
        {
            StartupService.SetEnabled(true, value);
            RefreshStartupStatus();
        }
        QueueSave();
    }

    partial void OnShowToastChanged(bool value) { Settings.ShowToast = value; QueueSave(); }

    partial void OnStartWithWindowsChanged(bool value)
    {
        Settings.StartWithWindows = value;
        StartupService.SetEnabled(value, StartMinimized);
        RefreshStartupStatus();
        QueueSave();
    }

    private void RefreshStartupStatus()
    {
        var command = StartupService.GetCommand();
        StartupStatusText = string.IsNullOrWhiteSpace(command)
            ? "未写入开机启动项"
            : "已写入：" + command;
    }

    [RelayCommand]
    private void RepairStartup()
    {
        StartWithWindows = true;
        var ok = StartupService.SetEnabled(true, StartMinimized);
        RefreshStartupStatus();
        AddToast(ok ? "启动项已写入" : "启动项写入失败",
            ok ? (StartupService.GetCommand() ?? "") : "请检查当前用户注册表权限",
            ok ? "#34D399" : "#F87171");
    }

    partial void OnBufferModeIndexChanged(int value)
    {
        Settings.BufferMode = value;
        OnPropertyChanged(nameof(BufferModeText));
        QueueSave();
        if (IsRunning && !_restarting) _ = RestartEngineAsync();
    }

    partial void OnIsRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(PowerButtonText));
        UpdateStatus();
    }

    partial void OnIsManualOverrideChanged(bool value) => OnPropertyChanged(nameof(ManualBadgeText));
    public string ManualBadgeText => IsManualOverride ? "手动" : "自动";

    partial void OnThemeChanged(string value)
    {
        ThemeService.Apply(value);
        Settings.Theme = value;
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(ThemeGlyph));
        OnPropertyChanged(nameof(ThemeName));
        QueueSave();
    }

    [RelayCommand]
    private void ToggleTheme() => IsLightTheme = !IsLightTheme;

    private void UpdateStatus()
    {
        if (IsRunning)
        {
            StatusText = IsBypassed ? "旁路中" : "运行中";
            StatusDetail = _takeoverActive ? "已接管系统输出 · 实时处理" : "实时处理 · 未接管系统输出";
            EngineStateText = IsBypassed ? "BYPASS" : "LIVE";
        }
        else
        {
            StatusText = "待机";
            StatusDetail = "点击电源启动";
            EngineStateText = "STANDBY";
        }
        TakeoverStateText = _takeoverActive && SelectedInput != null
            ? $"系统默认输出已接管 → {SelectedInput.DisplayName}"
            : "未接管系统输出";
        OnPropertyChanged(nameof(TakeoverBadgeText));
    }

    [RelayCommand]
    private void TogglePower()
    {
        if (IsBusy) return;
        if (IsRunning) StopEngine(true);
        else StartEngine();
    }

    private void StartEngine()
    {
        var input = SelectedInput;
        var output = SelectedOutput;
        if (input == null)
        {
            AddToast("无法启动", "未检测到虚拟声卡，请先在设备页选择输入设备", "#F87171");
            return;
        }
        if (output == null)
        {
            AddToast("无法启动", "请先选择输出设备", "#F87171");
            return;
        }

        IsBusy = true;
        try
        {
            if (TakeoverEnabled)
            {
                var currentDefault = PolicyConfig.GetDefaultDeviceId();
                if (currentDefault != null && currentDefault != input.Id)
                {
                    _previousDefaultId = currentDefault;
                }
                else
                {
                    _previousDefaultId = !string.IsNullOrEmpty(Settings.LastDefaultDeviceId) && Settings.LastDefaultDeviceId != input.Id
                        ? Settings.LastDefaultDeviceId
                        : output.Id;
                }

                Settings.LastDefaultDeviceId = _previousDefaultId;
                Settings.WasTakeoverActive = true;
                if (!_deviceService.SetDefault(input.Id))
                {
                    AddToast("接管失败", "无法设置系统默认输出，请检查音频服务", "#FBBF24");
                }
                else
                {
                    _takeoverActive = true;
                    _settingsService.Save();
                }
            }

            _engine.Start(input, output, BufferModeIndex,
                SelectedPreset ?? Presets.First(), MasterVolumePercent / 100.0, IsBypassed);

            IsRunning = true;
            InputFormatText = _engine.InputFormatText;
            OutputFormatText = _engine.OutputFormatText;
            LatencyText = $"{_engine.LatencyMs:0} ms";
            UpdateStatus();
            AddToast("音频处理已启动", $"{input.DisplayName} → {output.DisplayName}", "#34D399");
            _ = ApplyRuleAfterStartAsync();
        }
        catch (Exception ex)
        {
            Log.Error("启动音频引擎失败", ex);
            AddToast("启动失败", ex.Message, "#F87171");
            RestoreSystemDefault();
            IsRunning = false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ApplyRuleAfterStartAsync()
    {
        await Task.Delay(1200);
        if (IsRunning) ApplyRuleForCurrent(force: true);
    }

    private void StopEngine(bool restoreDefault)
    {
        try { _engine.Stop(); } catch (Exception ex) { Log.Warn("停止引擎: " + ex.Message); }
        IsRunning = false;
        PeakL = 0;
        PeakR = 0;
        Spectrum = new float[56];
        InputFormatText = "—";
        OutputFormatText = "—";
        LatencyText = "—";
        FillText = "—";
        if (restoreDefault) RestoreSystemDefault();
        UpdateStatus();
        AddToast("已停止处理", "系统输出已恢复", "#94A3B8");
    }

    private async Task RestartEngineAsync()
    {
        if (_restarting || !IsRunning) return;
        _restarting = true;
        try
        {
            var wasTakeover = _takeoverActive;
            _engine.Stop();
            await Task.Delay(120);
            var input = SelectedInput;
            var output = SelectedOutput;
            if (input == null || output == null) return;

            if (wasTakeover)
            {
                _deviceService.SetDefault(input.Id);
                _takeoverActive = true;
            }

            _engine.Start(input, output, BufferModeIndex,
                SelectedPreset ?? Presets.First(), MasterVolumePercent / 100.0, IsBypassed);
            InputFormatText = _engine.InputFormatText;
            OutputFormatText = _engine.OutputFormatText;
            LatencyText = $"{_engine.LatencyMs:0} ms";
            UpdateStatus();
            ApplyRuleForCurrent(force: true);
        }
        catch (Exception ex)
        {
            Log.Error("重启音频引擎失败", ex);
            AddToast("切换失败", ex.Message, "#F87171");
            IsRunning = false;
        }
        finally
        {
            _restarting = false;
        }
    }

    private void RestoreSystemDefault()
    {
        if (!_takeoverActive && !Settings.WasTakeoverActive) return;
        var target = _previousDefaultId;
        if (string.IsNullOrEmpty(target) || target == Settings.InputDeviceId)
            target = SelectedOutput?.Id;
        if (!string.IsNullOrEmpty(target))
        {
            if (!PolicyConfig.SetDefaultDevice(target) && SelectedOutput != null)
                PolicyConfig.SetDefaultDevice(SelectedOutput.Id);
        }
        _takeoverActive = false;
        Settings.WasTakeoverActive = false;
        QueueSave();
        UpdateStatus();
    }

    [RelayCommand]
    private void ToggleBypass()
    {
        IsBypassed = !IsBypassed;
        AddToast(IsBypassed ? "已旁路" : "已恢复处理", IsBypassed ? "EQ 暂时直通" : "EQ 重新生效", "#FBBF24");
    }

    [RelayCommand]
    private void ResumeAuto()
    {
        IsManualOverride = false;
        _lastAutoSourceKey = CurrentSource?.Key;
        ApplyRuleForCurrent(force: true);
        AddToast("自动切换已恢复", "将根据来源与输出自动匹配预设", "#22D3EE");
    }

    [RelayCommand]
    private void TestTone()
    {
        var device = IsRunning ? SelectedInput : SelectedOutput;
        if (device == null)
        {
            AddToast("无法播放测试音", "请先选择设备", "#F87171");
            return;
        }
        try
        {
            TonePlayer.Play(device.Id);
            AddToast("测试音播放中", IsRunning ? "1 kHz 正弦波经虚拟声卡进入处理链" : $"输出到 {device.DisplayName}", "#22D3EE");
        }
        catch (Exception ex)
        {
            AddToast("测试音失败", ex.Message, "#F87171");
        }
    }

    [RelayCommand]
    private void RefreshDevicesNow()
    {
        RefreshDevices();
        AddToast("设备已刷新", $"{InputDevices.Count} 个输入 · {OutputDevices.Count} 个输出", "#22D3EE");
    }

    [RelayCommand]
    private void RestoreDefault()
    {
        if (string.IsNullOrEmpty(_previousDefaultId) && SelectedOutput == null)
        {
            AddToast("无需恢复", "当前没有接管记录", "#94A3B8");
            return;
        }
        if (IsRunning) StopEngine(false);
        RestoreSystemDefault();
        AddToast("系统输出已恢复", PolicyConfig.GetDefaultDeviceName() ?? "", "#34D399");
    }

    [RelayCommand]
    private void OpenSoundSettings() => _deviceService.OpenSoundSettings();

    [RelayCommand]
    private void OpenAppVolumeSettings() => _deviceService.OpenAppVolumeSettings();

    [RelayCommand]
    private void OpenLogs()
    {
        try { Process.Start(new ProcessStartInfo(Log.LogDirectory) { UseShellExecute = true }); } catch { }
    }

    [RelayCommand]
    private void CreateShortcut()
    {
        if (ShortcutService.CreateDesktopShortcut())
            AddToast("快捷方式已创建", "桌面上的「声境 Sonora」", "#34D399");
        else
            AddToast("创建失败", "无法写入桌面快捷方式", "#F87171");
    }

    [RelayCommand]
    private void AddRule()
    {
        EditingRuleId = null;
        var key = CurrentSource?.Key ?? "*";
        var label = CurrentSource?.DisplayName ?? "任意应用";
        SelectSourceOption(key);
        RuleSourceKey = key;
        RuleSourceLabel = label;
        SelectedRuleOutput = RuleOutputChoices.FirstOrDefault(o => o.Id == (SelectedOutput?.Id ?? "*")) ?? RuleOutputChoices.FirstOrDefault();
        SelectedRulePreset = SelectedPreset ?? Presets.FirstOrDefault();
        IsAddingRule = true;
        OnPropertyChanged(nameof(RuleDialogTitle));
    }

    private void InitializeSourceOptions()
    {
        foreach (var (key, label) in SourceCatalog.Common)
            RuleSourceOptions.Add(new SourceOption { Key = key, Label = label });
        RuleSourceOptions.Add(new SourceOption { Key = "", Label = "自定义…", IsCustom = true });
        _suppressSourceOption = true;
        SelectedRuleSourceOption = RuleSourceOptions[0];
        _suppressSourceOption = false;
    }

    private void SelectSourceOption(string? key)
    {
        var option = RuleSourceOptions.FirstOrDefault(o =>
            !o.IsCustom && string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase));
        _suppressSourceOption = true;
        SelectedRuleSourceOption = option ?? RuleSourceOptions.LastOrDefault(o => o.IsCustom);
        _suppressSourceOption = false;
    }

    partial void OnSelectedRuleSourceOptionChanged(SourceOption? value)
    {
        if (_suppressSourceOption || value == null || value.IsCustom) return;
        RuleSourceKey = value.Key;
        RuleSourceLabel = value.Label;
    }

    [RelayCommand]
    private void EditRule(Rule? rule)
    {
        if (rule == null) return;
        EditingRuleId = rule.Id;
        SelectSourceOption(rule.SourceKey);
        RuleSourceKey = rule.SourceKey;
        RuleSourceLabel = rule.SourceLabel;
        SelectedRuleOutput = RuleOutputChoices.FirstOrDefault(o => o.Id == rule.OutputId) ?? RuleOutputChoices.FirstOrDefault();
        SelectedRulePreset = Settings.FindPreset(rule.PresetId) ?? Presets.FirstOrDefault();
        IsAddingRule = true;
        OnPropertyChanged(nameof(RuleDialogTitle));
    }

    [RelayCommand]
    private void SaveRule()
    {
        var key = (RuleSourceKey ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(key)) key = "*";
        if (key != "*" && !key.Contains('.')) key += ".exe";

        var label = string.IsNullOrWhiteSpace(RuleSourceLabel)
            ? (key == "*" ? "任意应用" : SourceDetector.FriendlyName(Path.GetFileNameWithoutExtension(key)))
            : RuleSourceLabel.Trim();

        var output = SelectedRuleOutput ?? RuleOutputChoices.FirstOrDefault() ?? new RuleOption { Id = "*", Label = "任意输出", IsAny = true };
        var preset = SelectedRulePreset ?? Presets.FirstOrDefault();
        if (preset == null) return;

        Rule? rule;
        if (IsEditingRule)
        {
            rule = Rules.FirstOrDefault(r => r.Id == EditingRuleId);
            if (rule == null)
            {
                rule = new Rule();
                Rules.Add(rule);
            }
        }
        else
        {
            rule = new Rule();
            Rules.Add(rule);
        }

        rule.SourceKey = key;
        rule.SourceLabel = label;
        rule.OutputId = output.Id;
        rule.OutputLabel = output.Label;
        rule.PresetId = preset.Id;
        rule.PresetName = preset.Name;
        rule.Enabled = true;

        Settings.Rules = Rules.ToList();
        _settingsService.Save();
        IsAddingRule = false;
        EditingRuleId = null;
        AddToast("规则已保存", $"{label} × {output.Label} → {preset.Name}", "#34D399");
        ApplyRuleForCurrent(force: true);
    }

    [RelayCommand]
    private void CancelRule()
    {
        IsAddingRule = false;
        EditingRuleId = null;
    }

    [RelayCommand]
    private void UseSource(SourceInfo? source)
    {
        if (source == null) return;
        SelectSourceOption(source.Key);
        RuleSourceKey = source.Key;
        RuleSourceLabel = source.DisplayName;
    }

    [RelayCommand]
    private void DeleteRule(Rule? rule)
    {
        if (rule == null) return;
        Rules.Remove(rule);
        Settings.Rules = Rules.ToList();
        _settingsService.Save();
        AddToast("规则已删除", rule.ComboText, "#94A3B8");
        ApplyRuleForCurrent(force: true);
    }

    [RelayCommand]
    private void OpenSavePreset()
    {
        if (SelectedPreset == null) return;
        IsRenameMode = false;
        PresetDialogTitle = "保存为自定义预设";
        PresetNameInput = UniquePresetName(SelectedPreset.Name + " 自定义");
        IsPresetDialogOpen = true;
    }

    [RelayCommand]
    private void OpenRenamePreset()
    {
        if (SelectedPreset == null) return;
        if (SelectedPreset.Builtin)
        {
            AddToast("内置预设不可重命名", "先另存为自定义预设，再自由命名", "#FBBF24");
            return;
        }
        IsRenameMode = true;
        PresetDialogTitle = "重命名自定义预设";
        PresetNameInput = SelectedPreset.Name;
        IsPresetDialogOpen = true;
    }

    [RelayCommand]
    private void ConfirmPresetName()
    {
        if (SelectedPreset == null) return;
        var name = (PresetNameInput ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            AddToast("名称不能为空", "请输入一个预设名称", "#F87171");
            return;
        }
        if (name.Length > 28) name = name[..28];

        if (IsRenameMode)
        {
            SelectedPreset.Name = name;
            foreach (var rule in Settings.Rules.Where(r => r.PresetId == SelectedPreset.Id))
                rule.PresetName = name;
            foreach (var rule in Rules.Where(r => r.PresetId == SelectedPreset.Id))
                rule.PresetName = name;
            _settingsService.Save();
            AddToast("预设已重命名", name, "#34D399");
        }
        else
        {
            var custom = SelectedPreset.Clone();
            custom.Id = Guid.NewGuid().ToString("N");
            custom.Name = UniquePresetName(name);
            custom.Builtin = false;
            custom.Tag = "CUSTOM";
            Presets.Add(custom);
            Settings.Presets.Add(custom);
            ApplyPreset(custom, manual: true);
            _settingsService.Save();
            AddToast("自定义预设已保存", custom.Name, custom.Accent);
        }

        IsPresetDialogOpen = false;
    }

    [RelayCommand]
    private void CancelPresetName() => IsPresetDialogOpen = false;

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPreset == null) return;
        if (SelectedPreset.Builtin)
        {
            AddToast("无法删除", "内置预设不可删除，可先复制为自定义预设", "#FBBF24");
            return;
        }
        var removed = SelectedPreset;
        Presets.Remove(removed);
        Settings.Presets.Remove(removed);
        foreach (var rule in Rules.Where(r => r.PresetId == removed.Id))
        {
            rule.PresetId = Presets.FirstOrDefault()?.Id ?? "";
            rule.PresetName = Presets.FirstOrDefault()?.Name ?? "—";
        }
        var next = Presets.FirstOrDefault();
        if (next != null) ApplyPreset(next, manual: false);
        _settingsService.Save();
        AddToast("预设已删除", removed.Name, "#94A3B8");
    }

    [RelayCommand]
    private void ResetPresets()
    {
        var result = MessageBox.Show("将恢复全部内置预设，并清除自定义预设与自动规则。是否继续？",
            "恢复默认预设", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

        Presets.Clear();
        Settings.Presets = PresetLibrary.CreateBuiltins();
        foreach (var p in Settings.Presets) Presets.Add(p);
        Rules.Clear();
        Settings.Rules.Clear();
        Settings.ComboRulesSeeded = false;
        _settingsService.SeedRulesIfEmpty(OutputDevices);
        _settingsService.SeedComboRules(OutputDevices);
        ReloadRules();
        var first = Presets.FirstOrDefault();
        if (first != null) ApplyPreset(first, manual: false);
        _settingsService.Save();
        AddToast("已恢复默认预设", "内置音效与规则已重建", "#34D399");
    }

    private void OnEngineFaulted(object? sender, string message)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            AddToast("音频引擎异常", message, "#F87171");
            Log.Error("音频引擎异常: " + message);
        });
    }

    public void AddToast(string title, string message, string accent = "#22D3EE")
    {
        if (!ShowToast) return;
        var toast = new ToastMessage { Title = title, Message = message, Accent = accent };
        Application.Current?.Dispatcher.Invoke(() =>
        {
            lock (_toastLock)
            {
                Toasts.Add(toast);
                while (Toasts.Count > 3) Toasts.RemoveAt(0);
                LatestToast = toast;
            }
            _ = RemoveToastAsync(toast);
        });
    }

    private async Task RemoveToastAsync(ToastMessage toast)
    {
        await Task.Delay(3800);
        Application.Current?.Dispatcher.Invoke(() =>
        {
            lock (_toastLock)
            {
                Toasts.Remove(toast);
                if (LatestToast == toast) LatestToast = null;
            }
        });
    }

    private void QueueSave()
    {
        if (_saveTimer == null) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void Shutdown()
    {
        if (_disposed) return;
        _disposed = true;
        _meterTimer.Stop();
        _autoTimer.Stop();
        _deviceTimer.Stop();
        _saveTimer.Stop();
        if (IsRunning) StopEngine(true);
        else RestoreSystemDefault();
        _settingsService.Save();
        _engine.Dispose();
        _sourceDetector.Dispose();
        _deviceService.Dispose();
    }

    public void Dispose() => Shutdown();
}

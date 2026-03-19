using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace SmsTest.WpfApp;

public partial class MainWindow : Window
{
    private readonly MainWindowVm _vm;

    public MainWindow()
    {
        InitializeComponent();

        _vm = new MainWindowVm();
        DataContext = _vm;

        Load();
    }

    private void Load()
    {
        var comments = LoadComments();

        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .Build();

        var names = config.GetSection("EnvironmentVariables").Get<string[]>() ?? Array.Empty<string>();
        if (names.Length == 0)
            names = ["Name1", "Name2", "Name3"];

        foreach (var name in names.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var current = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User) ?? "";

            comments.TryGetValue(name.Trim(), out var comment);

            _vm.Items.Add(new EnvVarItem(name.Trim(), current, comment ?? ""));
        }

        _vm.Status = "Готово";
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var items = _vm.Items.ToArray();

        var valueChanged = items
            .Where(x => !string.Equals(x.Value, x.OriginalValue, StringComparison.Ordinal))
            .ToArray();

        var commentChanged = items
            .Where(x => !string.Equals(x.Comment, x.OriginalComment, StringComparison.Ordinal))
            .ToArray();

        if (valueChanged.Length == 0 && commentChanged.Length == 0)
        {
            _vm.Status = "Нет изменений";
            return;
        }

        var target = EnvironmentVariableTarget.User;
        _vm.Status = "Сохранение...";

        await System.Threading.Tasks.Task.Run(() =>
        {
            foreach (var item in valueChanged)
                Environment.SetEnvironmentVariable(item.Name, item.Value, target);

            foreach (var item in valueChanged)
            {
                Log.Information("Изменена переменная {Name} (target={Target}): '{Old}' -> '{New}'",
                    item.Name, target, item.OriginalValue, item.Value);
            }

            if (valueChanged.Length > 0 || commentChanged.Length > 0)
                SaveComments(items);
        });

        foreach (var item in items)
            item.Accept();

        var totalChanged = valueChanged.Length + commentChanged.Length;
        _vm.Status = $"Сохранено: {totalChanged}";
    }

    private static Dictionary<string, string> LoadComments()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(AppContext.BaseDirectory, "env-comments.txt");
        if (!File.Exists(path))
            return result;

        foreach (var line in File.ReadAllLines(path))
        {
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#"))
                continue;

            var parts = line.Split('=', 2);
            if (parts.Length != 2)
                continue;

            var name = parts[0].Trim();
            var comment = parts[1];
            if (string.IsNullOrWhiteSpace(name))
                continue;

            result[name] = comment;
        }

        return result;
    }

    private static void SaveComments(IEnumerable<EnvVarItem> items)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "env-comments.txt");
        var lines = items
            .Where(i => !string.IsNullOrWhiteSpace(i.Name))
            .Select(i => $"{i.Name}={i.Comment ?? ""}");

        File.WriteAllLines(path, lines);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            return;

        DragMove();
    }

    public sealed class MainWindowVm : INotifyPropertyChanged
    {
        public ObservableCollection<EnvVarItem> Items { get; } = new();

        private string _status = "";
        public string Status
        {
            get => _status;
            set { _status = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class EnvVarItem : INotifyPropertyChanged
    {
        public EnvVarItem(string name, string value, string comment = "")
        {
            Name = name;
            _value = value;
            OriginalValue = value;
            _comment = comment;
            OriginalComment = comment;
        }

        public string Name { get; }
        public string OriginalValue { get; private set; }
        public string OriginalComment { get; private set; }

        private string _value;
        public string Value
        {
            get => _value;
            set { _value = value; OnPropertyChanged(); }
        }

        private string _comment = "";
        public string Comment
        {
            get => _comment;
            set { _comment = value; OnPropertyChanged(); }
        }

        public void Accept()
        {
            OriginalValue = Value;
            OriginalComment = Comment;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
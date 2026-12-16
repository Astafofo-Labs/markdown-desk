using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Windows.Forms;

namespace MarkdownDesk;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    private readonly TextBox _folder = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly TextBox _search = new() { Dock = DockStyle.Fill };
    private readonly ListBox _files = new() { Dock = DockStyle.Fill };
    private readonly ListBox _bookmarks = new() { Dock = DockStyle.Fill };
    private readonly RichTextBox _source = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false };
    private readonly RichTextBox _preview = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly List<string> _bookmarkPaths = [];
    private string? _root;
    private string? _currentFile;

    private static string BookmarkFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MarkdownDesk", "bookmarks.json");

    public MainForm()
    {
        Text = "Markdown Desk";
        Width = 1100;
        Height = 720;
        MinimumSize = new Size(800, 500);

        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = 72, ColumnCount = 5, RowCount = 2, Padding = new Padding(6) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(new Button { Text = "Choose folder…", AutoSize = true }, 0, 0);
        top.Controls.Add(_folder, 1, 0);
        top.Controls.Add(new Button { Text = "Search", AutoSize = true }, 2, 0);
        top.Controls.Add(_search, 3, 0);
        var bookmarkButton = new Button { Text = "Bookmark current", AutoSize = true };
        top.Controls.Add(bookmarkButton, 4, 0);
        top.Controls.Add(new Label { Text = "Markdown files", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        top.SetColumnSpan(_search, 1);
        var main = new SplitContainer { Dock = DockStyle.Fill };
        var side = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        side.Panel1.Controls.Add(_files);
        side.Panel2.Controls.Add(_bookmarks);
        main.Panel1.Controls.Add(side);
        var documents = new SplitContainer { Dock = DockStyle.Fill };
        documents.Panel1.Controls.Add(_source);
        documents.Panel2.Controls.Add(_preview);
        main.Panel2.Controls.Add(documents);
        Controls.Add(main);
        Controls.Add(top);
        top.BringToFront();

        _files.SelectedIndexChanged += (_, _) => OpenSelectedFile();
        _bookmarks.SelectedIndexChanged += (_, _) => OpenSelectedBookmark();
        ((Button)top.GetControlFromPosition(0, 0)!).Click += (_, _) => ChooseFolder();
        ((Button)top.GetControlFromPosition(2, 0)!).Click += (_, _) => SearchFiles();
        bookmarkButton.Click += (_, _) => AddBookmark();
        LoadBookmarks();
    }

    private void ChooseFolder()
    {
        using var picker = new FolderBrowserDialog { Description = "Choose a folder containing Markdown documents" };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;
        _root = picker.SelectedPath;
        _folder.Text = _root;
        SearchFiles();
    }

    private void SearchFiles()
    {
        if (string.IsNullOrWhiteSpace(_root) || !Directory.Exists(_root))
        {
            MessageBox.Show(this, "Choose an existing folder first.", "Markdown Desk");
            return;
        }

        var query = _search.Text.Trim();
        var results = new List<string>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(_root, "*.md", SearchOption.AllDirectories)
                         .Concat(Directory.EnumerateFiles(_root, "*.markdown", SearchOption.AllDirectories))
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                if (query.Length == 0 || Path.GetFileName(path).Contains(query, StringComparison.OrdinalIgnoreCase)
                    || File.ReadAllText(path).Contains(query, StringComparison.OrdinalIgnoreCase))
                    results.Add(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Could not search this folder: {error.Message}", "Search error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _files.BeginUpdate();
        _files.Items.Clear();
        _files.Items.AddRange(results.Cast<object>().ToArray());
        _files.EndUpdate();
        if (results.Count == 0)
            ClearDocument();
    }

    private void OpenSelectedFile()
    {
        if (_files.SelectedItem is string path)
            OpenDocument(path);
    }

    private void OpenSelectedBookmark()
    {
        if (_bookmarks.SelectedIndex >= 0 && _bookmarks.SelectedIndex < _bookmarkPaths.Count)
            OpenDocument(_bookmarkPaths[_bookmarks.SelectedIndex]);
    }

    private void OpenDocument(string path)
    {
        try
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("The bookmarked document no longer exists.", path);
            var text = File.ReadAllText(path);
            _currentFile = path;
            Text = $"Markdown Desk — {Path.GetFileName(path)}";
            _source.Text = text;
            _preview.Text = MarkdownPreview.Render(text);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, error.Message, "Could not open document",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void AddBookmark()
    {
        if (_currentFile is null)
        {
            MessageBox.Show(this, "Open a document before bookmarking it.", "Markdown Desk");
            return;
        }
        if (!_bookmarkPaths.Contains(_currentFile, StringComparer.OrdinalIgnoreCase))
        {
            _bookmarkPaths.Add(_currentFile);
            _bookmarks.Items.Add(_currentFile);
            SaveBookmarks();
        }
    }

    private void LoadBookmarks()
    {
        try
        {
            if (File.Exists(BookmarkFile))
                _bookmarkPaths.AddRange(JsonSerializer.Deserialize<List<string>>(File.ReadAllText(BookmarkFile)) ?? []);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Bookmarks could not be loaded: {error.Message}", "Markdown Desk");
        }
        foreach (var path in _bookmarkPaths)
            _bookmarks.Items.Add(path);
    }

    private void SaveBookmarks()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BookmarkFile)!);
            File.WriteAllText(BookmarkFile, JsonSerializer.Serialize(_bookmarkPaths), Encoding.UTF8);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Bookmarks could not be saved: {error.Message}", "Markdown Desk");
        }
    }

    private void ClearDocument()
    {
        _currentFile = null;
        _source.Clear();
        _preview.Clear();
        Text = "Markdown Desk";
    }
}

internal static class MarkdownPreview
{
    public static string Render(string markdown)
    {
        var output = new StringBuilder();
        var inCode = false;
        foreach (var line in markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inCode = !inCode;
                output.AppendLine();
                continue;
            }
            if (inCode)
            {
                output.AppendLine("    " + line);
                continue;
            }

            var heading = Regex.Match(trimmed, @"^(#{1,6})\s+(.+)$");
            if (heading.Success)
            {
                output.AppendLine(heading.Groups[2].Value.ToUpperInvariant());
                output.AppendLine();
            }
            else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                output.AppendLine("• " + InlineText(trimmed[2..]));
            else if (Regex.IsMatch(trimmed, @"^\d+\.\s"))
                output.AppendLine("• " + InlineText(Regex.Replace(trimmed, @"^\d+\.\s", "")));
            else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                output.AppendLine("│ " + InlineText(trimmed[2..]));
            else if (trimmed.Length == 0)
                output.AppendLine();
            else
                output.AppendLine(InlineText(trimmed));
        }
        return output.ToString();
    }

    private static string InlineText(string text)
    {
        var result = Regex.Replace(text, @"\[([^\]]+)\]\([^)]+\)", "$1");
        result = result.Replace("**", "").Replace("__", "").Replace("`", "");
        result = Regex.Replace(result, @"(?<!\w)\*([^*]+)\*(?!\w)", "$1");
        return Regex.Replace(result, @"(?<!\w)_([^_]+)_(?!\w)", "$1");
    }
}

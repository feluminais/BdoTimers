using System.Collections.ObjectModel;
using System.Windows;
using BdoTimers.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BdoTimers.App.ViewModels;

/// <summary>
/// A task of a Today panel; the first of a list shows the list's name when more than one list is on. Its name opens the
/// To-do screen. A task with sub-tasks is one line, with how far along it is, and its arrow opens them under it.
/// </summary>
public sealed partial class ListedTask : ObservableObject
{
    readonly Action _showTodo;

    public ListedTask(string? listName, TodoRowViewModel row, Action showTodo)
    {
        _listName = listName;
        Row = row;
        _showTodo = showTodo;
        row.Children.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasChildren));
    }

    public TodoRowViewModel Row { get; }
    [ObservableProperty] private string? _listName;
    [ObservableProperty] private bool _isExpanded;
    public bool HasChildren => Row.Children.Count > 0;

    [RelayCommand]
    void ToggleExpanded() => IsExpanded = !IsExpanded;

    [RelayCommand]
    void ShowTodo() => _showTodo();
}

/// <summary>
/// One of Today's task panels, Daily or Weekly: what is still open in the active lists of its cadence, how far along they
/// are, and a way on to the To-do screen. Its heading opens the list when there is just the one, else the To-do screen.
/// </summary>
public sealed partial class TaskPanelViewModel : ObservableObject
{
    /// <summary>Open tasks a panel has room for; the rest are counted.</summary>
    const int MaxTasks = 6;

    readonly AppServices _services;
    readonly TodoCadence _cadence;
    readonly TodoViewModel _todo;
    readonly Action _showTodo;
    Guid? _onlyList;

    public ObservableCollection<ListedTask> Tasks { get; } = [];
    [ObservableProperty] private bool _hasLists;
    /// <summary>Whether Today shows the panel: Settings allows it, and a weekly one also needs a list on.</summary>
    [ObservableProperty] private bool _isShown;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private double _fraction;
    /// <summary>"+2 more" when open tasks don't fit; "To-do" when no list is on; otherwise nothing. It opens the To-do screen.</summary>
    [ObservableProperty] private string? _footer;
    [ObservableProperty] private string _headingTip = "To-do";

    public TaskPanelViewModel(AppServices services, TodoViewModel todo, Action showTodo, TodoCadence cadence)
    {
        _services = services;
        _cadence = cadence;
        _todo = todo;
        _showTodo = showTodo;
        todo.Synced += Rebuild;
        services.Settings.Changed += () => Application.Current?.Dispatcher.BeginInvoke(UpdateShown);
        Rebuild();
    }

    public string Heading => _cadence == TodoCadence.Daily ? "Daily tasks" : "Weekly tasks";

    [RelayCommand]
    void ShowTodo() => _showTodo();

    [RelayCommand]
    void OpenList()
    {
        if (_onlyList is { } id) _todo.Open(id);
        else _showTodo();
    }

    void Rebuild()
    {
        var lists = _services.Todos.Current.Lists.Where(l => !l.Deleted && l.Enabled && l.Cadence == _cadence).ToList();
        var (done, total) = Count(lists);
        HasLists = lists.Count > 0;
        _onlyList = lists.Count == 1 ? lists[0].Id : null;
        HeadingTip = _onlyList is null ? "To-do" : "Edit list";
        Summary = $"{done}/{total}";
        Fraction = total == 0 ? 0 : (double)done / total;

        var open = OpenTasks(lists.Count > 1);
        // A task that stays keeps its line, so one that was opened stays open while its sub-tasks are ticked.
        Tasks.Sync(open.Take(MaxTasks), (task, next) => ReferenceEquals(task.Row, next.Row),
            next => new ListedTask(next.ListName, next.Row, _showTodo), (task, next) => task.ListName = next.ListName);
        Footer = !HasLists ? "To-do" : open.Count > MaxTasks ? $"+{open.Count - MaxTasks} more" : null;
        UpdateShown();
    }

    /// <summary>The unchecked rows of this cadence's lists; with several lists, the first row of each carries the list's name.</summary>
    List<(string? ListName, TodoRowViewModel Row)> OpenTasks(bool nameLists)
    {
        var open = new List<(string? ListName, TodoRowViewModel Row)>();
        foreach (var card in (_cadence == TodoCadence.Daily ? _todo.DailyOn : _todo.WeeklyOn))
            foreach (var row in card.Rows.Where(r => r.Checked != true))
                open.Add((nameLists && open.All(t => t.ListName != card.Name) ? card.Name : null, row));
        return open;
    }

    void UpdateShown()
    {
        var today = _services.Settings.Current.Today;
        IsShown = _cadence == TodoCadence.Daily ? today.ShowDaily : today.ShowWeekly && HasLists;
    }

    static (int Done, int Total) Count(IEnumerable<TodoList> lists)
    {
        var progress = lists.Select(l => TodoOps.Progress(l.Rows)).ToList();
        return (progress.Sum(p => p.Done), progress.Sum(p => p.Total));
    }
}

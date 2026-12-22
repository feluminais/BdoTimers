using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using BdoTimers.Core.Model;
using BdoTimers.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BdoTimers.App.ViewModels.Panels;

public sealed partial class TodoListPanelViewModel : ObservableObject, IPanel
{
    readonly AppServices _services;
    readonly IPanelHost _host;
    readonly Guid _id;
    readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    List<TodoOutlineRow> _outline = [];
    /// <summary>The stored rows the outline has taken in, which tells a row removed here from one added elsewhere.</summary>
    HashSet<Guid> _known = [];
    bool _loading;
    bool _saving;
    bool _nameDirty;
    bool _rowsDirty;

    [ObservableProperty] private string _name = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanFinish))] private bool _invalidName;
    [ObservableProperty] private bool _enabled = true;

    public bool IsNew { get; }
    public bool CanFinish => !InvalidName;
    public Confirmation Delete { get; }
    public ObservableCollection<TodoEditRowViewModel> Rows { get; } = [];
    public event Action<Guid>? FocusRequested;

    public TodoListPanelViewModel(AppServices services, IPanelHost host, Guid id, bool isNew = false)
    {
        _services = services;
        _host = host;
        _id = id;
        IsNew = isNew;
        Delete = new Confirmation(DeleteList, hideAfter: false);
        _saveTimer.Tick += (_, _) => Flush();
        services.Todos.Changed += OnStoreChanged;
        Refresh();
    }

    void OnStoreChanged()
    {
        if (_saving) return;
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            var list = _services.Todos.Current.Lists.FirstOrDefault(l => l.Id == _id);
            if (list is null || list.Deleted) return;
            // A reset clears checks and an agent can check or add tasks. Unfinished rows and focus stay.
            TakeIn(list.Rows);
            _loading = true;
            ShowAddedRows();
            if (!_nameDirty) Name = list.Name;
            Enabled = list.Enabled;
            _loading = false;
        });
    }

    void Refresh()
    {
        var list = _services.Todos.Current.Lists.FirstOrDefault(l => l.Id == _id);
        if (list is null || list.Deleted) return;
        _saveTimer.Stop();
        _nameDirty = false;
        _rowsDirty = false;
        _loading = true;
        Name = list.Name;
        InvalidName = false;
        Enabled = list.Enabled;
        _outline = TodoOutline.Flatten(list.Rows);
        _known = Ids(_outline);
        RebuildRows();
        _loading = false;
    }

    void RebuildRows()
    {
        Rows.Clear();
        for (var i = 0; i < _outline.Count; i++)
            Rows.Add(new TodoEditRowViewModel(this, _outline[i], TodoOutline.CountChildren(_outline, i)));
    }

    /// <summary>Shows rows the outline took in from storage, leaving the others so the one being typed in keeps focus.</summary>
    void ShowAddedRows()
    {
        for (var i = 0; i < _outline.Count; i++)
        {
            var children = TodoOutline.CountChildren(_outline, i);
            if (i < Rows.Count && Rows[i].Id == _outline[i].Id) Rows[i].ChildCount = children;
            else Rows.Insert(i, new TodoEditRowViewModel(this, _outline[i], children));
        }
    }

    partial void OnNameChanged(string value)
    {
        if (_loading) return;
        InvalidName = string.IsNullOrWhiteSpace(value);
        _nameDirty = true;
        ArmSave();
    }

    partial void OnEnabledChanged(bool value)
    {
        if (_loading) return;
        try
        {
            _saving = true;
            _services.Todos.SetEnabled(_id, value);
        }
        catch (StateSaveException)
        {
            Refresh();
            throw;
        }
        finally { _saving = false; }
    }

    internal void UpdateText(Guid rowId, string text)
    {
        var index = _outline.FindIndex(row => row.Id == rowId);
        if (index < 0) return;
        _outline[index] = _outline[index] with { Text = text };
        _rowsDirty = true;
        ArmSave();
    }

    void ArmSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    void Flush()
    {
        _saveTimer.Stop();
        try
        {
            _saving = true;
            if (_nameDirty && !InvalidName) _services.Todos.Rename(_id, Name);
            if (_rowsDirty) SaveRows();
            _nameDirty = false;
            _rowsDirty = false;
        }
        catch (StateSaveException)
        {
            Refresh();
            _nameDirty = _rowsDirty = false;
            throw;
        }
        finally { _saving = false; }
    }

    void SaveRows()
    {
        // Storage may have changed since the last look, with its notice still queued for this thread.
        TakeIn(_services.Todos.Current.Lists.First(l => l.Id == _id).Rows);
        _services.Todos.ReplaceRows(_id, TodoOutline.Build(_outline));
        _known.UnionWith(Ids(_outline));
    }

    void TakeIn(IReadOnlyList<TodoRow> stored)
    {
        _outline = TodoOutline.Merge(_outline, stored, _known);
        _known.UnionWith(Ids(TodoOutline.Flatten(stored)));
    }

    static HashSet<Guid> Ids(IEnumerable<TodoOutlineRow> rows) => rows.Select(row => row.Id).ToHashSet();

    void ChangeStructure(Action<List<TodoOutlineRow>> change, Guid? focus = null)
    {
        Flush();
        var next = _outline.ToList();
        change(next);
        if (next.SequenceEqual(_outline)) return;
        _outline = next;
        try
        {
            _saving = true;
            SaveRows();
            RebuildRows();
            if (focus is { } id) FocusRequested?.Invoke(id);
        }
        catch (StateSaveException)
        {
            Refresh();
            throw;
        }
        finally { _saving = false; }
    }

    [RelayCommand]
    void AddRow()
    {
        var id = Guid.NewGuid();
        ChangeStructure(rows => rows.Add(new TodoOutlineRow(id, "", false, 0)), id);
    }

    public void Enter(Guid id)
    {
        var newId = Guid.NewGuid();
        ChangeStructure(rows => TodoOutline.InsertAfter(rows, rows.FindIndex(r => r.Id == id), newId), newId);
    }

    public bool Indent(Guid id)
    {
        var index = _outline.FindIndex(r => r.Id == id);
        if (!TodoOutline.CanIndent(_outline, index)) return false;
        ChangeStructure(rows => TodoOutline.TryIndent(rows, index), id);
        return true;
    }

    public bool Outdent(Guid id)
    {
        var index = _outline.FindIndex(r => r.Id == id);
        if (!TodoOutline.CanOutdent(_outline, index)) return false;
        ChangeStructure(rows => TodoOutline.TryOutdent(rows, index), id);
        return true;
    }

    public bool Backspace(Guid id)
    {
        var index = _outline.FindIndex(r => r.Id == id);
        if (index < 0 || !string.IsNullOrEmpty(_outline[index].Text) || TodoOutline.CountChildren(_outline, index) > 0)
            return false;
        var focus = index > 0 ? _outline[index - 1].Id : (Guid?)null;
        ChangeStructure(rows => TodoOutline.Remove(rows, index), focus);
        return true;
    }

    public void Move(Guid id, int direction)
    {
        var index = _outline.FindIndex(r => r.Id == id);
        ChangeStructure(rows => TodoOutline.TryMove(rows, index, direction), id);
    }

    public bool CanMoveTo(Guid sourceId, Guid targetId, out bool below)
    {
        var source = _outline.FindIndex(r => r.Id == sourceId);
        var target = _outline.FindIndex(r => r.Id == targetId);
        var can = TodoOutline.CanMoveTo(_outline, source, target);
        below = can && source < target;
        return can;
    }

    public void MoveTo(Guid sourceId, Guid targetId)
    {
        if (!CanMoveTo(sourceId, targetId, out _)) return;
        ChangeStructure(rows => TodoOutline.MoveTo(
            rows, rows.FindIndex(r => r.Id == sourceId), rows.FindIndex(r => r.Id == targetId)), sourceId);
    }

    public void AddChild(Guid id)
    {
        var index = _outline.FindIndex(r => r.Id == id);
        if (index < 0 || _outline[index].Level != 0) return;
        var childId = Guid.NewGuid();
        ChangeStructure(rows => TodoOutline.AddChild(rows, rows.FindIndex(r => r.Id == id), childId), childId);
    }

    public void Remove(Guid id)
    {
        var index = _outline.FindIndex(r => r.Id == id);
        if (index >= 0) ChangeStructure(rows => TodoOutline.Remove(rows, index));
    }

    void DeleteList()
    {
        _host.CompletePanelEdits();
        Flush();
        _services.Undo.DeleteTodoList(_id);
        _host.ClosePanel();
    }

    public void OnClosed()
    {
        Flush();
        _services.Todos.Changed -= OnStoreChanged;
        if (IsNew && _services.Todos.Current.Lists.FirstOrDefault(l => l.Id == _id) is { } list &&
            list.Name == TodoStore.NewListName && list.Rows.Count == 0) _services.Todos.Delete(_id);
    }
}

public sealed partial class TodoEditRowViewModel : ObservableObject
{
    readonly TodoListPanelViewModel _owner;
    public Guid Id { get; }
    public int Level { get; }
    public Thickness Indent => new(Level * 24, 0, 0, 0);
    public bool CanAddChild => Level == 0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RemovalQuestion))] private int _childCount;
    public string RemovalQuestion => $"Remove this row and {(ChildCount == 1 ? "1 row" : $"{ChildCount} rows")} under it?";
    [ObservableProperty] private string _text;
    /// <summary>Asked only for a row with children, which go with it.</summary>
    public Confirmation Removal { get; }

    public TodoEditRowViewModel(TodoListPanelViewModel owner, TodoOutlineRow row, int childCount)
    {
        _owner = owner;
        Id = row.Id;
        Level = row.Level;
        _childCount = childCount;
        _text = row.Text;
        Removal = new Confirmation(() => _owner.Remove(Id), hideAfter: false);
    }

    [RelayCommand]
    void AddChild() => _owner.AddChild(Id);

    [RelayCommand]
    void Remove()
    {
        if (ChildCount > 0) Removal.IsAsking = true;
        else _owner.Remove(Id);
    }

    partial void OnTextChanged(string value) => _owner.UpdateText(Id, value);
}

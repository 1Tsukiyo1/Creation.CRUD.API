using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskClient.Models;
using TaskClient.Services;

namespace TaskClient.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly ITaskApiClient _api;
    private List<TaskItem> _allTasks = [];

    public ObservableCollection<TaskItem> Tasks { get; } = [];

    public IReadOnlyList<string> FilterOptions { get; } = ["Все", "Активные", "Выполненные"];

    [ObservableProperty]
    public partial string SelectedFilter { get; set; } = "Все";

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string NewTaskTitle { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DeleteCommand))]
    public partial TaskItem? SelectedTask { get; set; }

    [ObservableProperty]
    public partial string EditTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool EditIsCompleted { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand), nameof(AddCommand), nameof(SaveCommand), nameof(DeleteCommand), nameof(ToggleCompleteCommand))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    public bool HasSelection => SelectedTask is not null;

    public MainViewModel(ITaskApiClient api)
    {
        _api = api;
    }

    partial void OnSelectedFilterChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnSearchQueryChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnSelectedTaskChanged(TaskItem? value)
    {
        EditTitle = value?.Title ?? string.Empty;
        EditIsCompleted = value?.IsCompleted ?? false;
    }

    private bool CanRun() => !IsLoading;

    private bool CanAdd() => !IsLoading && !string.IsNullOrWhiteSpace(NewTaskTitle);

    private bool CanEditSelected() => !IsLoading && SelectedTask is not null;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task LoadAsync()
    {
        await RunAsync(ReloadCoreAsync);
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        var title = NewTaskTitle.Trim();
        if (title.Length == 0)
            return;

        await RunAsync(async () =>
        {
            var created = await _api.CreateAsync(new TaskItem { Title = title });
            await ReloadCoreAsync();
            SelectedTask = Tasks.FirstOrDefault(t => t.Id == created.Id);
            NewTaskTitle = string.Empty;
        });
    }

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task SaveAsync()
    {
        if (SelectedTask is not { } selected)
            return;

        var title = EditTitle.Trim();
        if (title.Length == 0)
        {
            ErrorMessage = "Название задачи не может быть пустым.";
            return;
        }

        var updated = new TaskItem
        {
            Id = selected.Id,
            Title = title,
            IsCompleted = EditIsCompleted
        };

        await RunAsync(async () =>
        {
            var ok = await _api.UpdateAsync(updated);
            await ReloadCoreAsync();

            if (!ok)
            {
                ErrorMessage = "Задача не найдена на сервере (404). Список обновлён.";
                return;
            }

            SelectedTask = Tasks.FirstOrDefault(t => t.Id == updated.Id);
        });
    }

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task DeleteAsync()
    {
        if (SelectedTask is not { } selected)
            return;

        var id = selected.Id;
        await RunAsync(async () =>
        {
            var ok = await _api.DeleteAsync(id);
            await ReloadCoreAsync();

            if (!ok)
                ErrorMessage = "Задача не найдена на сервере (404). Список обновлён.";
        });
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ToggleCompleteAsync(TaskItem? task)
    {
        if (task is null)
            return;

        var updated = new TaskItem
        {
            Id = task.Id,
            Title = task.Title,
            IsCompleted = task.IsCompleted
        };

        await RunAsync(async () =>
        {
            var previousSelectedId = SelectedTask?.Id;
            var ok = await _api.UpdateAsync(updated);
            await ReloadCoreAsync();

            if (!ok)
            {
                ErrorMessage = "Задача не найдена на сервере (404). Список обновлён.";
                return;
            }

            if (previousSelectedId.HasValue)
            {
                SelectedTask = Tasks.FirstOrDefault(t => t.Id == previousSelectedId.Value);
            }
        });
    }

    private void ApplyFilter()
    {
        var previousSelectedId = SelectedTask?.Id;

        IEnumerable<TaskItem> filtered = SelectedFilter switch
        {
            "Активные" => _allTasks.Where(t => !t.IsCompleted),
            "Выполненные" => _allTasks.Where(t => t.IsCompleted),
            _ => _allTasks
        };

        if (!string.IsNullOrWhiteSpace(SearchQuery))
        {
            var query = SearchQuery.Trim();
            filtered = filtered.Where(t => t.Title.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        SelectedTask = null;
        Tasks.Clear();
        foreach (var task in filtered)
            Tasks.Add(task);

        if (previousSelectedId.HasValue)
        {
            SelectedTask = Tasks.FirstOrDefault(t => t.Id == previousSelectedId.Value);
        }
    }

    private async Task ReloadCoreAsync()
    {
        var tasks = await _api.GetAllAsync();
        _allTasks = tasks.ToList();
        ApplyFilter();
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsLoading)
            return;

        ErrorMessage = string.Empty;
        IsLoading = true;

        try
        {
            await action();
        }
        catch (HttpRequestException ex)
        {
            ErrorMessage = $"Ошибка обращения к API: {ex.Message}";
        }
        catch (TaskCanceledException)
        {
            ErrorMessage = "Сервер не ответил вовремя.";
        }
        finally
        {
            IsLoading = false;
        }
    }
}

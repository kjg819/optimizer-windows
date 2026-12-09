using Optimizer.Core.Checks;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class CheckGroupViewModel : ObservableObject
{
    public CheckGroupViewModel(CheckCategory category, IEnumerable<CheckItemViewModel> items)
    {
        Category = category;
        Items = items.ToList();
    }

    public CheckCategory Category { get; }

    public string Label => CheckLabels.Category(Category);

    public IReadOnlyList<CheckItemViewModel> Items { get; }

    public string CountText
    {
        get
        {
            var problems = Items.Count(i => i.Status is CheckStatus.Warn or CheckStatus.Fail);
            var checkedCount = Items.Count(i => i.IsChecked);

            if (checkedCount == 0)
            {
                return $"{Items.Count}개 항목";
            }

            return problems == 0
                ? $"{Items.Count}개 항목 · 이상 없음"
                : $"{Items.Count}개 항목 · 문제·권장 {problems}개";
        }
    }

    public void RaiseCounts() => OnPropertyChanged(nameof(CountText));
}

namespace Scrimshot.UI.Annotations;

/// <summary>Nesne bazlı geri al / yinele yığını.</summary>
public sealed class AnnotationHistory
{
    private readonly List<Annotation> _items = new();
    private readonly Stack<Annotation> _redo = new();

    public IReadOnlyList<Annotation> Items => _items;

    public bool CanUndo => _items.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public event Action? Changed;

    public void Add(Annotation annotation)
    {
        _items.Add(annotation);
        _redo.Clear();
        Changed?.Invoke();
    }

    public bool Undo()
    {
        if (_items.Count == 0)
        {
            return false;
        }

        var last = _items[^1];
        _items.RemoveAt(_items.Count - 1);
        _redo.Push(last);
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        _items.Add(_redo.Pop());
        Changed?.Invoke();
        return true;
    }

    public void Clear()
    {
        _items.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }

    /// <summary>Bir sonraki adım numarası: mevcut en büyük numara + 1 (geri almayla doğal olarak azalır).</summary>
    public int NextStepNumber() => _items.OfType<StepAnnotation>().Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;
}

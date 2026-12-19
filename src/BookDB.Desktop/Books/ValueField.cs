using System;
using System.Collections;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Books;

/// <summary>
/// What one number or date box holds: the text as typed, and whether it can be stored. The text lives here and not in
/// the box, so text that cannot be read holds the save on whatever tab it stands, and goes when another book is loaded.
/// </summary>
public abstract class ValueField : ObservableObject, INotifyDataErrorInfo
{
    private string _text = string.Empty;
    private bool _left;

    protected ValueField(string name) => Name = name;

    /// <summary>The box's label, to name it in a message.</summary>
    public string Name { get; }

    public string Text
    {
        get => _text;
        set
        {
            if (!SetProperty(ref _text, value ?? string.Empty)) return;
            _left = false;
            IsValid = TryRead(_text);
            RaiseValidity();
            Edited?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>False while the text cannot be stored.</summary>
    public bool IsValid { get; private set; } = true;

    public bool HasErrors => !IsValid && (_left || IsComplete(_text));

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    /// <summary>The user changed the text; a value loaded or shown again does not raise it.</summary>
    public event EventHandler? Edited;

    /// <summary>Focus left the box: text not finished is now an error too.</summary>
    public void Leave()
    {
        if (_left) return;
        _left = true;
        RaiseValidity();
    }

    public IEnumerable GetErrors(string? propertyName) =>
        propertyName == nameof(Text) && HasErrors ? [ErrorText] : Array.Empty<string>();

    protected abstract string ErrorText { get; }

    /// <summary>Takes the value the text stands for; false, and the value as it was, when it stands for none.</summary>
    protected abstract bool TryRead(string text);

    /// <summary>Whether the text is long enough to be judged while it is still being typed.</summary>
    protected virtual bool IsComplete(string text) => true;

    protected void ShowText(string text)
    {
        _left = false;
        IsValid = true;
        SetProperty(ref _text, text, nameof(Text));
        RaiseValidity();
    }

    private void RaiseValidity()
    {
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(Text)));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(HasErrors));
    }
}

/// <summary>A <see cref="ValueField"/> and the value its text stands for.</summary>
public abstract class ValueField<T> : ValueField where T : struct
{
    private readonly bool _isRequired;
    private string _shownText = string.Empty;
    private T? _shown;
    private T? _value;

    protected ValueField(string name, bool isRequired = false) : base(name) => _isRequired = isRequired;

    /// <summary>The last value the text stood for. Setting it counts as typing it.</summary>
    public T? Value
    {
        get => _value;
        internal set => Text = value is { } given ? Format(given) : string.Empty;
    }

    /// <summary>Shows a value without counting it as typed. Left as shown, it is stored exactly as it was given.</summary>
    public void Show(T? value)
    {
        _shown = value;
        _shownText = value is { } given ? Format(given) : string.Empty;
        _value = value;
        ShowText(_shownText);
    }

    protected abstract string Format(T value);

    protected abstract T? Parse(string text);

    protected sealed override bool TryRead(string text)
    {
        var trimmed = text.Trim();
        if (text == _shownText)
            _value = _shown;
        else if (trimmed.Length == 0 && !_isRequired)
            _value = null;
        else if (Parse(trimmed) is { } parsed)
            _value = parsed;
        else
            return false;
        return true;
    }
}

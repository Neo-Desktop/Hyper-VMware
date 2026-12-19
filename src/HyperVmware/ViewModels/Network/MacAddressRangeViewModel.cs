using HyperVmware.Networking;
using HyperVmware.Services;

namespace HyperVmware.ViewModels.Network;

/// <summary>
/// The view model of the MAC Address Range dialog. Hyper-V gives the addresses in this range to new virtual
/// network adapters that use a dynamic MAC address. The dialog writes the range to the host when the user clicks OK.
/// </summary>
public sealed class MacAddressRangeViewModel : ObservableObject
{
    private readonly INetworkService _service;
    private string _minimumText = string.Empty;
    private string _maximumText = string.Empty;
    private string? _errorText;
    private bool _isBusy;

    /// <summary>
    /// Makes the view model. Call <see cref="LoadAsync"/> to read the range.
    /// </summary>
    /// <param name="service">The network service of the host.</param>
    public MacAddressRangeViewModel(INetworkService service)
    {
        _service = service;
    }

    /// <summary>The host display name.</summary>
    public string HostName => _service.HostDisplayName;

    /// <summary>The first address text.</summary>
    public string MinimumText
    {
        get => _minimumText;
        set
        {
            if (SetProperty(ref _minimumText, value?.Trim() ?? string.Empty))
            {
                OnPropertyChanged(nameof(CountText));
            }
        }
    }

    /// <summary>The last address text.</summary>
    public string MaximumText
    {
        get => _maximumText;
        set
        {
            if (SetProperty(ref _maximumText, value?.Trim() ?? string.Empty))
            {
                OnPropertyChanged(nameof(CountText));
            }
        }
    }

    /// <summary>The number of addresses in the range, as text.</summary>
    public string CountText
    {
        get
        {
            long count = MacAddressRange.FromText(_minimumText, _maximumText).Count;
            return count > 0 ? $"{count:N0} addresses" : "The range is not correct.";
        }
    }

    /// <summary>The last problem, or null.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>True when <see cref="ErrorText"/> has a value.</summary>
    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>True while the dialog reads or writes the host.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    /// <summary>True while the dialog does not read or write the host.</summary>
    public bool IsIdle => !_isBusy;

    /// <summary>
    /// Reads the range from the host.
    /// </summary>
    /// <returns>A task that completes when the fields have the range.</returns>
    public async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            MacAddressRange range = await _service.GetMacAddressRangeAsync();
            MinimumText = MacAddress.Format(range.Minimum);
            MaximumText = MacAddress.Format(range.Maximum);
            ErrorText = null;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Checks the range and writes it to the host.
    /// </summary>
    /// <returns>True when the host has the new range.</returns>
    public async Task<bool> ApplyAsync()
    {
        MacAddressRange range = MacAddressRange.FromText(_minimumText, _maximumText);
        IReadOnlyList<string> errors = range.Validate();
        if (errors.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, errors);
            return false;
        }

        IsBusy = true;
        try
        {
            await _service.SetMacAddressRangeAsync(range);
            ErrorText = null;
            return true;
        }
        catch (HyperVServiceException ex)
        {
            ErrorText = ex.Message;
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

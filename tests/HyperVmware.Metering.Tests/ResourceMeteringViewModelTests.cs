using HyperVmware.Services;
using HyperVmware.Services.Metering;
using HyperVmware.ViewModels.Metering;
using Xunit;

namespace HyperVmware.Metering.Tests;

/// <summary>
/// Tests of <see cref="DemoVmMeteringService"/> through the base class, and of <see cref="ResourceMeteringViewModel"/>.
/// </summary>
public sealed class ResourceMeteringViewModelTests
{
    private static readonly string Vm = Guid.NewGuid().ToString();

    private DateTime _now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
    private readonly DemoVmMeteringService _service;
    private readonly List<string> _questions = new();
    private bool _answer = true;

    /// <summary>
    /// Makes the demo service with a clock that the tests set.
    /// </summary>
    public ResourceMeteringViewModelTests()
    {
        _service = new DemoVmMeteringService(() => _now, TimeSpan.Zero);
    }

    /// <summary>
    /// Makes the view model with the recorded questions.
    /// </summary>
    /// <returns>The view model.</returns>
    private ResourceMeteringViewModel Create() => new(_service, Vm, "Web", q => { _questions.Add(q); return _answer; });

    /// <summary>The base class refuses an identifier that is not a GUID, and gives an empty result for no identifiers.</summary>
    [Fact]
    public async Task BaseChecksArguments()
    {
        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.GetReportAsync("not-a-guid", TestContext.Current.CancellationToken));
        Assert.Empty(await _service.GetReportsAsync(Array.Empty<string>(), TestContext.Current.CancellationToken));
    }

    /// <summary>The batched read gives one report for each GUID, with duplicates removed and upper case keys.</summary>
    [Fact]
    public async Task BatchedReadGivesEachVm()
    {
        string a = Guid.NewGuid().ToString(), b = Guid.NewGuid().ToString();
        await _service.SetEnabledAsync(a, true, TestContext.Current.CancellationToken);
        var reports = await _service.GetReportsAsync(new[] { a, b, a.ToUpperInvariant() }, TestContext.Current.CancellationToken);
        Assert.Equal(2, reports.Count);
        Assert.True(reports[a.ToUpperInvariant()].Enabled);
        Assert.False(reports[b.ToUpperInvariant()].Enabled);
    }

    /// <summary>Turn on, read after time passes, reset and turn off, as a user does in the dialog.</summary>
    [Fact]
    public async Task OnResetOffFlow()
    {
        ResourceMeteringViewModel model = Create();
        await model.RefreshAsync();
        Assert.False(model.IsEnabled);
        Assert.Empty(model.Rows);
        Assert.False(model.ResetCommand.CanExecute(null));
        Assert.Contains("off", model.StatusText, StringComparison.Ordinal);

        await model.ToggleAsync();
        Assert.True(model.IsEnabled);
        Assert.Empty(_questions);

        _now = _now.AddHours(2);
        await model.RefreshAsync();
        Assert.Equal(10, model.Rows.Count);
        Assert.Equal(2, model.Traffic.Count);
        Assert.Contains("2 hours", model.StatusText, StringComparison.Ordinal);

        await model.ResetAsync();
        Assert.Single(_questions);
        Assert.Equal(TimeSpan.Zero, model.Report!.Duration);

        _answer = false;
        await model.ToggleAsync();
        Assert.True(model.IsEnabled);

        _answer = true;
        await model.ToggleAsync();
        Assert.False(model.IsEnabled);
        Assert.Equal(3, _questions.Count);
        Assert.Null(model.ErrorText);
    }

    /// <summary>A reset of a virtual machine with metering off is an error of the host.</summary>
    [Fact]
    public async Task ResetWhenOffIsAnError()
    {
        await Assert.ThrowsAsync<HyperVServiceException>(() => _service.ResetAsync(Vm, TestContext.Current.CancellationToken));
    }
}

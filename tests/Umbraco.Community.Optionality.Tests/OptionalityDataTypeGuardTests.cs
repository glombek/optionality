using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalityDataTypeGuardTests
{
    private const string OptionalityAlias = Constants.PropertyEditors.OptionalityAlias;
    private static readonly Guid WrappedKey = Guid.NewGuid();

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();

    public OptionalityDataTypeGuardTests()
    {
        _dataTypeService.GetAsync(Arg.Any<Guid>()).Returns((IDataType?)null);
        SetExistingWrappers();
    }

    private void SetExistingWrappers(params IDataType[] wrappers) =>
        _dataTypeService.GetByEditorAliasAsync(OptionalityAlias).Returns(wrappers);

    /// <summary>A Data Type. With no <paramref name="id"/>, it's new.</summary>
    private static IDataType DataType(string editorAlias, Guid key, Guid? wraps = null, int id = 0)
    {
        IDataType dataType = Substitute.For<IDataType>();
        dataType.Id.Returns(id);
        dataType.HasIdentity.Returns(id != 0);
        dataType.Key.Returns(key);
        dataType.Name.Returns(editorAlias);
        dataType.EditorAlias.Returns(editorAlias);
        dataType.ConfigurationObject.Returns(
            editorAlias == OptionalityAlias ? new OptionalityConfiguration { InnerDataTypeKey = wraps } : null);
        return dataType;
    }

    private async Task<bool> IsStopped(IDataType dataType)
    {
        var notification = new DataTypeSavingNotification(dataType, new EventMessages());
        await new OptionalityDataTypeGuard(_dataTypeService, NullLogger<OptionalityDataTypeGuard>.Instance)
            .HandleAsync(notification, CancellationToken.None);
        return notification.Cancel;
    }

    [Theory]
    [InlineData(UmbracoAliases.Label)]
    [InlineData(OptionalityAlias)]
    public async Task ADataTypeThatCantBeWrapped_IsStopped_WhenItsWrapperWasImportedFirst(string editorAlias)
    {
        IDataType wrapper = DataType(OptionalityAlias, Guid.NewGuid(), wraps: WrappedKey, id: 10);
        Assert.False(await IsStopped(wrapper));
        SetExistingWrappers(wrapper);

        Assert.True(await IsStopped(DataType(editorAlias, WrappedKey)));
    }

    [Fact]
    public async Task ADataTypeThatCanBeWrapped_IsAllowed_WhenItsWrapperWasImportedFirst()
    {
        SetExistingWrappers(DataType(OptionalityAlias, Guid.NewGuid(), wraps: WrappedKey, id: 10));

        Assert.False(await IsStopped(DataType(UmbracoAliases.TextBox, WrappedKey)));
    }

    [Theory]
    [InlineData(UmbracoAliases.Label)]
    [InlineData(OptionalityAlias)]
    public async Task AnExistingWrappedDataType_CantBeSwitchedToAnEditorThatCantBeWrapped(string editorAlias)
    {
        SetExistingWrappers(DataType(OptionalityAlias, Guid.NewGuid(), wraps: WrappedKey, id: 10));

        Assert.True(await IsStopped(DataType(editorAlias, WrappedKey, id: 20)));
    }

    [Theory]
    [InlineData(UmbracoAliases.TextBox)]
    [InlineData(UmbracoAliases.Label)]
    [InlineData(OptionalityAlias)]
    public async Task ANewDataTypeThatNothingWraps_IsAllowed(string editorAlias)
    {
        SetExistingWrappers(
            DataType(OptionalityAlias, Guid.NewGuid(), wraps: WrappedKey, id: 10),
            DataType(OptionalityAlias, Guid.NewGuid(), wraps: null, id: 11));

        Assert.False(await IsStopped(DataType(editorAlias, Guid.NewGuid())));
    }

    [Fact]
    public async Task ANewDataTypeWithNoKeyYet_IsAllowed()
    {
        // A wrapper with an empty key saved, which no Data Type can have.
        SetExistingWrappers(DataType(OptionalityAlias, Guid.NewGuid(), wraps: Guid.Empty, id: 10));
        IDataEditor label = Substitute.For<IDataEditor>();
        label.Alias.Returns(UmbracoAliases.Label);
        var dataType = new DataType(label, Substitute.For<IConfigurationEditorJsonSerializer>()) { Name = "Label" };

        Assert.False(dataType.HasIdentity);
        Assert.False(await IsStopped(dataType));
    }

    [Fact]
    public async Task ADataTypeThatCanBeWrapped_DoesntLookForWrappers()
    {
        await IsStopped(DataType(UmbracoAliases.TextBox, Guid.NewGuid()));

        await _dataTypeService.DidNotReceiveWithAnyArgs().GetByEditorAliasAsync(default(string)!);
    }
}

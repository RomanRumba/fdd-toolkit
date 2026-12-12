using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Attachments.Commands.AddAttachment;
using Fdd.Core.Features.Attachments.Commands.RemoveAttachment;
using Fdd.Core.Features.Attachments.Queries.ListAttachments;
using Fdd.Core.Features.Connections.Commands.AddConnection;
using Fdd.Core.Features.Connections.Commands.RemoveConnection;
using Fdd.Core.Features.WorkItems.Commands.CancelWorkItem;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdd.Core.Tests.Features.Attachments;

public sealed class AttachmentTests : IAsyncLifetime
{
    private readonly string _share = Path.Combine(Path.GetTempPath(), "fdd-attachments-tests", Guid.NewGuid().ToString("N"));
    private CoreTestHost _host = null!;
    private Guid _owner, _author, _other, _dev, _feature;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start(services =>
            services.Replace(ServiceDescriptor.Singleton<IEncryptionKeyProvider>(Integrations.FixedKey.Random())));
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _other = await _host.AddPerson("Alex Other", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _host.ActAs(_author);
        _feature = (await _host.Send(new CreateFeatureCommand("Pay with a gift card", "At checkout."))).Value;
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        if (Directory.Exists(_share))
            Directory.Delete(_share, recursive: true);
    }

    private async Task<Guid> AddShare(string name = "attachments", string? folder = null)
    {
        Directory.CreateDirectory(folder ?? _share);
        var actor = _host.User.PersonId;
        _host.ActAs(_owner);
        var added = await _host.Send(new AddConnectionCommand(name, ServiceTypes.FileShare, folder ?? _share, ConnectionAuthType.None, null, null));
        Assert.True(added.IsSuccess, added.IsSuccess ? "" : added.Error!.Message);
        _host.ActAs(actor);
        return added.Value;
    }

    [Fact]
    public async Task An_attachment_gets_a_path_in_the_share_per_work_item_and_a_description()
    {
        await AddShare();

        var added = await _host.Send(new AddAttachmentCommand(_feature, @"C:\Users\sam\Desktop\gift card error.png", "The checkout page shows 'Card declined' in red."));

        Assert.True(added.IsSuccess, added.IsSuccess ? "" : added.Error!.Message);
        Assert.Equal(("gift card error.png", "image/png", "attachments"), (added.Value.FileName, added.Value.ContentType, added.Value.Connection));
        var expected = Path.Combine(_share, $"FDD-{_feature.ToString("N")[^8..]}", $"{added.Value.AttachmentId.ToString("N")[^8..]}-gift card error.png");
        Assert.Equal(expected, added.Value.CopyTo);
    }

    [Fact]
    public async Task The_list_shows_what_each_file_shows_and_whether_the_file_is_there()
    {
        await AddShare();
        var added = (await _host.Send(new AddAttachmentCommand(_feature, "flow.svg", "The payment flow with the gift card step."))).Value;

        var before = Assert.Single((await _host.Query(new ListAttachmentsQuery(_feature))).Value);
        Assert.Equal(("flow.svg", "image/svg+xml", "Sam Author", false), (before.FileName, before.ContentType, before.AddedBy, before.OnDisk));
        Assert.Equal("The payment flow with the gift card step.", before.Description);

        Directory.CreateDirectory(Path.GetDirectoryName(added.CopyTo)!);
        await File.WriteAllTextAsync(added.CopyTo, "<svg/>", TestContext.Current.CancellationToken);

        Assert.True(Assert.Single((await _host.Query(new ListAttachmentsQuery(_feature))).Value).OnDisk);
    }

    [Fact]
    public async Task When_the_server_cannot_see_the_share_it_does_not_guess()
    {
        await AddShare(folder: _share);
        await _host.Send(new AddAttachmentCommand(_feature, "x.png", "A screenshot."));
        Directory.Delete(_share, recursive: true);

        Assert.Null(Assert.Single((await _host.Query(new ListAttachmentsQuery(_feature))).Value).OnDisk);
    }

    [Fact]
    public async Task Without_an_attachments_folder_the_message_says_how_to_add_one()
    {
        var added = await _host.Send(new AddAttachmentCommand(_feature, "x.png", "A screenshot."));

        Assert.Equal(ErrorKind.NotFound, added.Error!.Kind);
        Assert.Contains("fdd connection add --name attachments --type file-share", added.Error!.Message);
    }

    [Fact]
    public async Task With_several_shares_one_is_named()
    {
        await AddShare("screens");
        await AddShare("logs", Path.Combine(_share, "logs"));

        var unnamed = await _host.Send(new AddAttachmentCommand(_feature, "x.png", "A screenshot."));
        Assert.Equal(ErrorKind.Invalid, unnamed.Error!.Kind);
        Assert.Contains("logs, screens", unnamed.Error!.Message);

        var named = await _host.Send(new AddAttachmentCommand(_feature, "app.log", "The stack trace.", Connection: "LOGS"));
        Assert.Equal(("logs", "text/plain"), (named.Value.Connection, named.Value.ContentType));
    }

    [Theory]
    [InlineData("", "A screenshot.", "needs a name")]
    [InlineData("x.png", " ", "Describe what the file shows")]
    public async Task A_name_and_a_description_are_required(string fileName, string description, string message)
    {
        await AddShare();

        var added = await _host.Send(new AddAttachmentCommand(_feature, fileName, description));

        Assert.Equal(ErrorKind.Invalid, added.Error!.Kind);
        Assert.Contains(message, added.Error!.Message);
    }

    [Fact]
    public async Task Nothing_is_attached_to_an_archived_work_item()
    {
        await AddShare();
        await _host.Send(new CancelWorkItemCommand(_feature, "Not needed."));

        var added = await _host.Send(new AddAttachmentCommand(_feature, "x.png", "A screenshot."));

        Assert.Equal(ErrorKind.Conflict, added.Error!.Kind);
    }

    [Fact]
    public async Task The_adder_or_a_developer_may_remove_an_attachment_and_gets_the_path_to_delete()
    {
        await AddShare();
        var first = (await _host.Send(new AddAttachmentCommand(_feature, "a.png", "First."))).Value;
        var second = (await _host.Send(new AddAttachmentCommand(_feature, "b.png", "Second."))).Value;

        _host.ActAs(_other);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new RemoveAttachmentCommand(first.AttachmentId))).Error!.Kind);

        _host.ActAs(_author);
        var removed = await _host.Send(new RemoveAttachmentCommand(first.AttachmentId));
        Assert.Equal(first.CopyTo, removed.Value.Path);

        _host.ActAs(_dev);
        Assert.True((await _host.Send(new RemoveAttachmentCommand(second.AttachmentId))).IsSuccess);
        Assert.Empty((await _host.Query(new ListAttachmentsQuery(_feature))).Value);
    }

    [Fact]
    public async Task A_share_with_attachments_cannot_be_removed()
    {
        var share = await AddShare();
        await _host.Send(new AddAttachmentCommand(_feature, "x.png", "A screenshot."));

        _host.ActAs(_owner);
        var removed = await _host.Send(new RemoveConnectionCommand(share));

        Assert.Equal(ErrorKind.Conflict, removed.Error!.Kind);
    }

    [Theory]
    [InlineData("https://files.example.com/fdd")]
    [InlineData("")]
    public async Task A_file_share_is_a_folder_not_a_web_address(string location)
    {
        _host.ActAs(_owner);

        var added = await _host.Send(new AddConnectionCommand("attachments", ServiceTypes.FileShare, location, ConnectionAuthType.None, null, null));

        Assert.Equal(ErrorKind.Invalid, added.Error!.Kind);
        Assert.Contains("folder or network share path", added.Error!.Message);
    }

    [Theory]
    [InlineData(@"\\fileserver\fdd", "FDD-1/ab-x.png", @"\\fileserver\fdd\FDD-1\ab-x.png")]
    [InlineData(@"C:\fdd\attachments\", "FDD-1/ab-x.png", @"C:\fdd\attachments\FDD-1\ab-x.png")]
    [InlineData("/srv/fdd/", "FDD-1/ab-x.png", "/srv/fdd/FDD-1/ab-x.png")]
    public void Paths_follow_the_style_of_the_share(string share, string location, string expected) =>
        Assert.Equal(expected, Fdd.Core.Features.Attachments.AttachmentStore.FullPath(share, location));

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("a:b*c?.png", "a_b_c_.png")]
    [InlineData("report.pdf", "report.pdf")]
    public void File_names_are_made_safe(string fileName, string expected) =>
        Assert.Equal(expected, Fdd.Core.Features.Attachments.AttachmentStore.SafeFileName(fileName));
}

using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;

namespace Fdd.Core.Features.Connections.Commands.AddConnection;

internal sealed class AddConnectionValidator : IValidator<AddConnectionCommand>
{
    public IEnumerable<string> Validate(AddConnectionCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
            yield return "The connection needs a name.";
        if (!ServiceTypes.All.Contains(command.ServiceType))
            yield return $"Unknown service type \"{command.ServiceType}\". Known: {string.Join(", ", ServiceTypes.All)}.";
        if (ServiceTypes.Trackers.Contains(command.ServiceType)
            && (!Uri.TryCreate(command.BaseUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
            yield return "An issue tracker's base URL is an https address, e.g. https://dev.azure.com/your-organization.";
        if (command.ServiceType == ServiceTypes.FileShare
            && (string.IsNullOrWhiteSpace(command.BaseUrl)
                || Uri.TryCreate(command.BaseUrl, UriKind.Absolute, out var web) && (web.Scheme == Uri.UriSchemeHttp || web.Scheme == Uri.UriSchemeHttps)))
            yield return "A file share's location is a folder or network share path, e.g. C:\\fdd\\attachments or \\\\fileserver\\fdd.";
        if (command.AuthType != ConnectionAuthType.None && string.IsNullOrEmpty(command.Secret))
            yield return "The secret (password, token or key) is missing.";
        if (command.AuthType == ConnectionAuthType.UsernamePassword && string.IsNullOrWhiteSpace(command.Username))
            yield return "A username is needed with a password.";
    }
}

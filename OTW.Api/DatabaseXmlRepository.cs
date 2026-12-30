using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace OTW.Api;

public sealed class DatabaseXmlRepository(AppDatabase database) : IXmlRepository
{
    public IReadOnlyCollection<XElement> GetAllElements() =>
        database.ReadProtectionKeys()
            .Select(xml => XElement.Parse(xml, LoadOptions.None))
            .ToArray();

    public void StoreElement(XElement element, string? friendlyName) =>
        database.StoreProtectionKey(
            element.ToString(SaveOptions.DisableFormatting),
            friendlyName);
}

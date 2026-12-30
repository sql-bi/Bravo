using System;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Host.PowerBI.Service;

/// <summary>
/// Represents the photo of an account as a data URL, because an image element can't send the API key.
/// </summary>
internal sealed record ServicePhotoInfo(string DataUrl)
{
    public ServicePhotoInfo(ServicePhoto photo)
        : this($"data:{photo.ContentType};base64,{Convert.ToBase64String(photo.Data)}")
    {
    }
}

using Android.Webkit;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;

namespace KarshCMS.Platforms.Android
{
    /// <summary>Lets the site's own video meetings use the camera and microphone, after Android asks the person.</summary>
    public class KarshChromeClient(IWebViewHandler handler) : MauiWebChromeClient(handler)
    {
        public override void OnPermissionRequest(PermissionRequest? request)
        {
            if (request == null) return;
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                var wanted = request.GetResources() ?? [];
                var ok = true;
                if (wanted.Contains(PermissionRequest.ResourceVideoCapture)) ok &= await Permissions.RequestAsync<Permissions.Camera>() == PermissionStatus.Granted;
                if (wanted.Contains(PermissionRequest.ResourceAudioCapture)) ok &= await Permissions.RequestAsync<Permissions.Microphone>() == PermissionStatus.Granted;
                if (ok) request.Grant(wanted); else request.Deny();
            });
        }
    }
}

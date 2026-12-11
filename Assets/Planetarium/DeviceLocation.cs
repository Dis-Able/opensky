using System;
using System.Collections;
using UnityEngine;

#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
using UnityEngine.Networking;
using UnityEngine.Scripting;
#endif

namespace Planetarium
{
    internal sealed class DeviceLocation
    {
        internal DeviceLocationStatus Status { get; private set; } = DeviceLocationStatus.Waiting;
        internal DeviceLocationFix? LastFix { get; private set; }
        internal event Action Changed;

#if UNITY_ANDROID && !UNITY_EDITOR
        private const float FixTimeout = 18f;
        private readonly MonoBehaviour owner;
        private Coroutine attempt;
        private const string SavedSiteKey = "Planetarium.LastAutomaticSite.v1";
        private readonly NetworkListener network = new();
        private UnityWebRequest request;
        private bool allowIp;
        private bool unityTracking;
        private bool tracking;
        private bool focused = Application.isFocused;
        private bool paused;
        private bool InForeground => focused && !paused;
#endif

        internal DeviceLocation(MonoBehaviour owner, bool useIp = false)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            this.owner = owner;
            allowIp = useIp;
            RestoreSite();
#endif
        }

        internal void SetIpAllowed(bool enabled, bool automatic)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            allowIp = enabled;
            if (!enabled)
            {
                if (request != null)
                    Cancel();
                if (PlayerPrefs.GetString(SavedSiteKey).EndsWith("|1", StringComparison.Ordinal))
                {
                    PlayerPrefs.DeleteKey(SavedSiteKey);
                    PlayerPrefs.Save();
                    LastFix = null;
                    SetStatus(DeviceLocationStatus.Unavailable);
                    Changed?.Invoke();
                }
            }
            if (automatic && (enabled || !LastFix.HasValue) && LastFix?.IsFresh(DateTimeOffset.UtcNow) != true)
                Retry();
#endif
        }

        internal void Retry(bool requestPrecise = false)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (attempt != null)
                return;
            SetStatus(DeviceLocationStatus.Waiting);
            attempt = owner.StartCoroutine(Acquire(requestPrecise));
#else
            SetStatus(DeviceLocationStatus.Unsupported);
#endif
        }

        internal void SetFocused(bool value)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            focused = value;
            HandleForegroundChange();
#endif
        }

        internal void SetPaused(bool value)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            paused = value;
            HandleForegroundChange();
#endif
        }

        internal void Cancel()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (attempt == null)
                return;
            StopRequest();
            owner.StopCoroutine(attempt);
            attempt = null;
            StopTracking();
            SetStatus(DeviceLocationStatus.Suspended);
#endif
        }

        private void SetStatus(DeviceLocationStatus next)
        {
            if (Status == next)
                return;
            Status = next;
            Changed?.Invoke();
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void RestoreSite()
        {
            string saved = PlayerPrefs.GetString(SavedSiteKey);
            LastFix = DeviceLocationFix.Restore(saved, DateTimeOffset.UtcNow, allowIp, HasPermission());
            if (saved.Length > 0 && !LastFix.HasValue)
                PlayerPrefs.DeleteKey(SavedSiteKey);
        }

        private void HandleForegroundChange()
        {
            if (!InForeground)
            {
                if (tracking || request != null)
                {
                    StopTracking();
                    StopRequest();
                    SetStatus(DeviceLocationStatus.Suspended);
                }
            }
            else if (!HasPermission() && LastFix.HasValue && LastFix.Value.Source != LocationSource.Ip)
            {
                RestoreSite();
                if (!LastFix.HasValue)
                    SetStatus(DeviceLocationStatus.PermissionDenied);
            }
        }

        private void StopRequest()
        {
            if (request == null)
                return;
            request.Abort();
            request.Dispose();
            request = null;
        }

        private IEnumerator Acquire(bool requestPrecise)
        {
            yield return null;
            try
            {
                while (!InForeground)
                    yield return null;
                yield return AcquireSystem(requestPrecise);
                if (Status == DeviceLocationStatus.Located || !allowIp ||
                    (LastFix?.IsFresh(DateTimeOffset.UtcNow) == true && LastFix.Value.Source != LocationSource.Ip))
                    yield break;

                while (allowIp)
                {
                    while (!InForeground && allowIp)
                        yield return null;
                    if (!allowIp)
                        yield break;
                    SetStatus(DeviceLocationStatus.IpLocating);
                    request = UnityWebRequest.Get("https://ipwho.is/?fields=success,latitude,longitude,city&lang=zh-CN");
                    request.timeout = 6;
                    request.redirectLimit = 0;
                    yield return request.SendWebRequest();
                    if (request == null)
                        continue;
                    if (allowIp && InForeground && request.result == UnityWebRequest.Result.Success &&
                        DeviceLocationFix.TryIp(request.downloadHandler.text, DateTimeOffset.UtcNow, out var fix))
                        Finish(fix, DeviceLocationStatus.IpFailed);
                    else
                        SetStatus(DeviceLocationStatus.IpFailed);
                    yield break;
                }
            }
            finally
            {
                StopRequest();
                attempt = null;
            }
        }

        private IEnumerator AcquireSystem(bool requestPrecise)
        {
            try
            {
                bool authorized = HasPermission();
                if (!authorized && LastFix?.Source != LocationSource.Ip)
                    RestoreSite();
                if (SystemLocationEnabled() == false)
                {
                    SetStatus(DeviceLocationStatus.SystemOff);
                    yield break;
                }

                if (!authorized || (requestPrecise && !HasPrecisePermission()))
                {
                    yield return RequestPermission(authorized);
                    if (!HasPermission())
                        yield break;
                }

                float deadline = 0f;
                float firstRecentAt = float.PositiveInfinity;
                DateTimeOffset? previous = LastFix?.Source is LocationSource.Device or LocationSource.Network
                    ? LastFix.Value.Timestamp : null;
                DeviceLocationFix? best = null;
                bool precise = false;
                DeviceLocationStatus rejection = DeviceLocationStatus.TimedOut;
                while (true)
                {
                    if (!InForeground)
                    {
                        yield return null;
                        continue;
                    }
                    if (!HasPermission())
                    {
                        RestoreSite();
                        SetStatus(DeviceLocationStatus.PermissionDenied);
                        yield break;
                    }

                    if (!tracking)
                    {
                        if (SystemLocationEnabled() == false)
                        {
                            SetStatus(DeviceLocationStatus.SystemOff);
                            yield break;
                        }
                        precise = HasPrecisePermission();
                        network.Start();
                        unityTracking = Input.location.isEnabledByUser;
                        if (!unityTracking && !network.Listening)
                        {
                            SetStatus(DeviceLocationStatus.Unavailable);
                            yield break;
                        }
                        if (unityTracking)
                            Input.location.Start(precise ? 100f : 1000f, 0f);
                        tracking = true;
                        deadline = Time.realtimeSinceStartup + FixTimeout;
                        firstRecentAt = float.PositiveInfinity;
                        best = null;
                        rejection = DeviceLocationStatus.TimedOut;
                        SetStatus(DeviceLocationStatus.Locating);
                    }

                    if (network.TryRead(out var networkFix))
                        Consider(networkFix);
                    var service = unityTracking ? Input.location.status : LocationServiceStatus.Failed;
                    if (service == LocationServiceStatus.Failed && !network.Listening)
                    {
                        if (SystemLocationEnabled() == false)
                            SetStatus(DeviceLocationStatus.SystemOff);
                        else
                            Finish(best, rejection == DeviceLocationStatus.TimedOut ? DeviceLocationStatus.Unavailable : rejection);
                        yield break;
                    }
                    if (service == LocationServiceStatus.Running)
                    {
                        var raw = Input.location.lastData;
                        if (raw.timestamp > 0d)
                        {
                            DeviceLocationStatus result = DeviceLocationFix.Read(raw.latitude, raw.longitude, raw.timestamp,
                                raw.horizontalAccuracy, DateTimeOffset.UtcNow, out var fix, approximate: !precise);
                            if (result == DeviceLocationStatus.Located)
                            {
                                Consider(fix);
                                result = DeviceLocationStatus.NoNewFix;
                            }
                            rejection = result;
                        }
                    }

                    float now = Time.realtimeSinceStartup;
                    bool ready = best.HasValue && !best.Value.Cached &&
                        (precise ? best.Value.AccuracyMeters <= 150f : now - firstRecentAt >= 2f);
                    if (ready || now >= deadline)
                    {
                        if (SystemLocationEnabled() == false)
                            SetStatus(DeviceLocationStatus.SystemOff);
                        else
                            Finish(best, rejection);
                        yield break;
                    }

                    yield return new WaitForSecondsRealtime(0.25f);
                }

                void Consider(DeviceLocationFix fix)
                {
                    if (previous.HasValue && fix.Timestamp <= previous.Value)
                        return;
                    if (fix.IsBetterThan(best))
                        best = fix;
                    if (!fix.Cached)
                        firstRecentAt = Mathf.Min(firstRecentAt, Time.realtimeSinceStartup);
                }
            }
            finally
            {
                StopTracking();
            }
        }

        private void Finish(DeviceLocationFix? sample, DeviceLocationStatus failure)
        {
            if (sample?.IsFresh(DateTimeOffset.UtcNow) != true)
            {
                SetStatus(failure);
                return;
            }
            LastFix = sample;
            PlayerPrefs.SetString(SavedSiteKey, sample.Value.SavedSite());
            PlayerPrefs.Save();
            SetStatus(DeviceLocationStatus.Located);
        }

        private IEnumerator RequestPermission(bool upgrading)
        {
            SetStatus(DeviceLocationStatus.PermissionPrompt);
            bool denied = false;
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionDenied += permission =>
            {
                if (permission == (upgrading ? Permission.FineLocation : Permission.CoarseLocation))
                    denied = true;
            };
            Permission.RequestUserPermissions(new[] { Permission.CoarseLocation, Permission.FineLocation }, callbacks);

            // System permission UI can temporarily take the headset app out of focus.
            float foregroundWait = 0f;
            while (!(upgrading ? HasPrecisePermission() : HasPermission()) && !denied && foregroundWait < 30f)
            {
                if (InForeground)
                    foregroundWait += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                yield return null;
            }

            if (!HasPermission())
                SetStatus(denied ? DeviceLocationStatus.PermissionDenied : DeviceLocationStatus.PermissionTimeout);
        }

        private static bool HasPermission() =>
            Permission.HasUserAuthorizedPermission(Permission.CoarseLocation) || HasPrecisePermission();

        private static bool HasPrecisePermission() => Permission.HasUserAuthorizedPermission(Permission.FineLocation);

        private static bool? SystemLocationEnabled()
        {
            // LocationService.isEnabledByUser can also be false before app permission is granted.
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var manager = activity?.Call<AndroidJavaObject>("getSystemService", "location");
                return manager?.Call<bool>("isLocationEnabled");
            }
            catch (AndroidJavaException)
            {
                return null;
            }
        }

        private void StopTracking()
        {
            network.Stop();
            if (unityTracking)
                Input.location.Stop();
            unityTracking = false;
            tracking = false;
        }

        // A headset ROM may expose Android's network provider even when Unity cannot start GPS.
        [Preserve]
        private sealed class NetworkListener : AndroidJavaProxy
        {
            private AndroidJavaObject manager;
            private readonly object gate = new();
            private DeviceLocationFix? latest;
            private bool approximate;
            internal bool Listening => manager != null;

            internal NetworkListener() : base("android.location.LocationListener") { }

            internal void Start()
            {
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    manager = activity?.Call<AndroidJavaObject>("getSystemService", "location");
                    if (manager == null || !manager.Call<bool>("isProviderEnabled", "network"))
                    {
                        Stop();
                        return;
                    }
                    approximate = !HasPrecisePermission();
                    using var cached = manager.Call<AndroidJavaObject>("getLastKnownLocation", "network");
                    if (cached != null)
                        ReadLocation(cached);
                    using var looper = new AndroidJavaClass("android.os.Looper");
                    using var main = looper.CallStatic<AndroidJavaObject>("getMainLooper");
                    manager.Call("requestLocationUpdates", "network", 1000L, 0f, this, main);
                }
                catch (AndroidJavaException)
                {
                    Stop();
                }
            }

            internal void Stop()
            {
                if (manager == null)
                    return;
                try { manager.Call("removeUpdates", this); }
                catch (AndroidJavaException) { /* Permission may have been revoked. */ }
                manager.Dispose();
                manager = null;
                lock (gate) latest = null;
            }

            internal bool TryRead(out DeviceLocationFix fix)
            {
                lock (gate)
                {
                    fix = latest.GetValueOrDefault();
                    latest = null;
                    return fix.Source == LocationSource.Network;
                }
            }

            private void ReadLocation(AndroidJavaObject location)
            {
                var status = DeviceLocationFix.Read(location.Call<double>("getLatitude"),
                    location.Call<double>("getLongitude"), location.Call<long>("getTime"),
                    location.Call<float>("getAccuracy"), DateTimeOffset.UtcNow, out var fix,
                    approximate, LocationSource.Network);
                if (status != DeviceLocationStatus.Located)
                    return;
                lock (gate)
                    if (manager != null && fix.IsBetterThan(latest))
                        latest = fix;
            }

            [Preserve] public void onLocationChanged(AndroidJavaObject location)
            {
                using (location)
                using (var list = new AndroidJavaClass("java.util.List"))
                {
                    // API 31 also dispatches a batch to the overloaded method of the same name.
                    if (!AndroidJNI.IsInstanceOf(location.GetRawObject(), list.GetRawClass()))
                    {
                        ReadLocation(location);
                        return;
                    }
                    int count = location.Call<int>("size");
                    for (int i = 0; i < count; i++)
                    {
                        using var item = location.Call<AndroidJavaObject>("get", i);
                        ReadLocation(item);
                    }
                }
            }
            [Preserve] public void onProviderDisabled(string provider) { }
            [Preserve] public void onProviderEnabled(string provider) { }
            [Preserve] public void onStatusChanged(string provider, int status, AndroidJavaObject extras) => extras?.Dispose();
        }
#endif
    }
}

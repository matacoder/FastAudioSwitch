using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FastAudioSwitch
{
    // One audio output endpoint as reported by Windows.
    internal sealed class AudioEndpoint
    {
        public string Id;
        public string FriendlyName;     // "Speakers (Realtek(R) Audio)"
        public string ShortName;        // "Speakers"
        public string AdapterName;      // "Realtek(R) Audio"
        public DeviceState State;

        public bool IsAvailable
        {
            get { return State == DeviceState.Active; }
        }
    }

    internal static class AudioDevices
    {
        private static readonly Guid ClsidMMDeviceEnumerator =
            new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid ClsidPolicyConfigClient =
            new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9");
        private static readonly Guid ClsidPolicyConfigVistaClient =
            new Guid("294935CE-F637-4E7C-A41B-AB255460B862");

        private const uint StgmRead = 0;

        internal static IMMDeviceEnumerator CreateEnumerator()
        {
            var type = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator);
            return (IMMDeviceEnumerator)Activator.CreateInstance(type);
        }

        // All render endpoints in the requested states, available ones first.
        public static List<AudioEndpoint> List(DeviceState states)
        {
            var result = new List<AudioEndpoint>();
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;
            try
            {
                enumerator = CreateEnumerator();
                if (enumerator.EnumAudioEndpoints(EDataFlow.Render, (uint)states, out collection) != 0)
                    return result;

                uint count;
                if (collection.GetCount(out count) != 0)
                    return result;

                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    try
                    {
                        if (collection.Item(i, out device) != 0 || device == null)
                            continue;
                        var endpoint = Describe(device);
                        if (endpoint != null)
                            result.Add(endpoint);
                    }
                    catch (Exception)
                    {
                        // One flaky endpoint must not break the whole list.
                    }
                    finally
                    {
                        Release(device);
                    }
                }
            }
            catch (Exception)
            {
            }
            finally
            {
                Release(collection);
                Release(enumerator);
            }

            result.Sort(delegate (AudioEndpoint a, AudioEndpoint b)
            {
                if (a.IsAvailable != b.IsAvailable)
                    return a.IsAvailable ? -1 : 1;
                return string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.CurrentCultureIgnoreCase);
            });
            return result;
        }

        private static AudioEndpoint Describe(IMMDevice device)
        {
            string id;
            if (device.GetId(out id) != 0 || string.IsNullOrEmpty(id))
                return null;

            uint state;
            device.GetState(out state);

            var endpoint = new AudioEndpoint();
            endpoint.Id = id;
            endpoint.State = (DeviceState)state;

            IPropertyStore store = null;
            try
            {
                if (device.OpenPropertyStore(StgmRead, out store) == 0 && store != null)
                {
                    endpoint.FriendlyName = ReadString(store, PropertyKey.FriendlyName);
                    endpoint.ShortName = ReadString(store, PropertyKey.DeviceDescription);
                    endpoint.AdapterName = ReadString(store, PropertyKey.InterfaceFriendlyName);
                }
            }
            catch (Exception)
            {
            }
            finally
            {
                Release(store);
            }

            if (string.IsNullOrEmpty(endpoint.FriendlyName))
                endpoint.FriendlyName = string.IsNullOrEmpty(endpoint.ShortName) ? id : endpoint.ShortName;
            if (string.IsNullOrEmpty(endpoint.ShortName))
                endpoint.ShortName = endpoint.FriendlyName;

            return endpoint;
        }

        private static string ReadString(IPropertyStore store, PropertyKey key)
        {
            // PROPVARIANT is 16 bytes on x86 and 24 on x64; over-allocating the
            // caller-owned buffer is safe for both.
            IntPtr buffer = Marshal.AllocCoTaskMem(32);
            try
            {
                for (int i = 0; i < 32; i += 4)
                    Marshal.WriteInt32(buffer, i, 0);

                if (store.GetValue(ref key, buffer) != 0)
                    return null;

                const ushort VT_LPWSTR = 31;
                const ushort VT_BSTR = 8;
                ushort vt = (ushort)Marshal.ReadInt16(buffer);
                if (vt != VT_LPWSTR && vt != VT_BSTR)
                    return null;

                IntPtr text = Marshal.ReadIntPtr(buffer, 8);
                return text == IntPtr.Zero ? null : Marshal.PtrToStringUni(text);
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                Ole32.PropVariantClear(buffer);
                Marshal.FreeCoTaskMem(buffer);
            }
        }

        // Endpoint id currently used for the given role, or null.
        public static string GetDefaultId(ERole role)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            try
            {
                enumerator = CreateEnumerator();
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, role, out device) != 0 || device == null)
                    return null;
                string id;
                return device.GetId(out id) == 0 ? id : null;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                Release(device);
                Release(enumerator);
            }
        }

        // Makes deviceId the default output. Console and Multimedia are always
        // set; Communications only when asked, so a separate headset can stay
        // the call device if that is what the user wants.
        public static bool SetDefault(string deviceId, bool includeCommunications)
        {
            if (string.IsNullOrEmpty(deviceId))
                return false;

            object client = null;
            try
            {
                var type = Type.GetTypeFromCLSID(ClsidPolicyConfigClient);
                client = Activator.CreateInstance(type);

                var modern = client as IPolicyConfig;
                if (modern != null)
                    return Apply(deviceId, includeCommunications, modern.SetDefaultEndpoint);
            }
            catch (Exception)
            {
            }
            finally
            {
                Release(client);
            }

            object legacy = null;
            try
            {
                var type = Type.GetTypeFromCLSID(ClsidPolicyConfigVistaClient);
                legacy = Activator.CreateInstance(type);

                var vista = legacy as IPolicyConfigVista;
                if (vista != null)
                    return Apply(deviceId, includeCommunications, vista.SetDefaultEndpoint);
            }
            catch (Exception)
            {
            }
            finally
            {
                Release(legacy);
            }

            return false;
        }

        private static bool Apply(string deviceId, bool includeCommunications, Func<string, ERole, int> set)
        {
            bool ok = set(deviceId, ERole.Console) == 0;
            ok &= set(deviceId, ERole.Multimedia) == 0;
            if (includeCommunications)
                ok &= set(deviceId, ERole.Communications) == 0;
            return ok;
        }

        private static void Release(object comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject))
            {
                try { Marshal.ReleaseComObject(comObject); }
                catch (Exception) { }
            }
        }
    }
}

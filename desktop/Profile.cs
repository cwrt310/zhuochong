using System;
using System.IO;
using System.Security.Principal;

namespace XiaobaDesktop
{
    internal static class Profile
    {
        internal static readonly string Home = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XiaobaDesktop");
        internal static readonly string Channel = @"Local\XiaobaDesktop-" + WindowsIdentity.GetCurrent().User.Value;
    }
}

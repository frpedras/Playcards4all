#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace Playcards4all.Editor
{
    public static class IosPostBuildProcessor
    {
        private const string BonjourServiceType = "_playcards._tcp";

        [PostProcessBuild(100)]
        public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

            UpdateInfoPlist(pathToBuiltProject);
            UpdateXcodeProjectSettings(pathToBuiltProject);
        }

        private static void UpdateInfoPlist(string projectPath)
        {
            string plistPath = Path.Combine(projectPath, "Info.plist");
            if (!File.Exists(plistPath))
            {
                return;
            }

            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);

            PlistElementDict root = plist.root;
            root.SetString(
                "NSLocalNetworkUsageDescription",
                "Cards 4 All uses the local wireless network to find nearby friends' card tables without needing internet access.");

            PlistElementArray bonjourServices = root.values.TryGetValue("NSBonjourServices", out PlistElement existing)
                ? existing.AsArray()
                : root.CreateArray("NSBonjourServices");

            bool alreadyListed = false;
            foreach (PlistElement item in bonjourServices.values)
            {
                if (item.AsString() == BonjourServiceType)
                {
                    alreadyListed = true;
                    break;
                }
            }

            if (!alreadyListed)
            {
                bonjourServices.AddString(BonjourServiceType);
            }

            // Keep iPhone strictly Portrait while allowing iPad to rotate into Landscape (centered portrait viewport).
            PlistElementArray ipadOrientations = root.CreateArray("UISupportedInterfaceOrientations~ipad");
            ipadOrientations.AddString("UIInterfaceOrientationPortrait");
            ipadOrientations.AddString("UIInterfaceOrientationPortraitUpsideDown");
            ipadOrientations.AddString("UIInterfaceOrientationLandscapeLeft");
            ipadOrientations.AddString("UIInterfaceOrientationLandscapeRight");

            plist.WriteToFile(plistPath);
        }

        private static void UpdateXcodeProjectSettings(string projectPath)
        {
            string pbxPath = PBXProject.GetPBXProjectPath(projectPath);
            if (!File.Exists(pbxPath))
            {
                return;
            }

            var project = new PBXProject();
            project.ReadFromFile(pbxPath);

            string unityFrameworkGuid = project.GetUnityFrameworkTargetGuid();
            if (!string.IsNullOrEmpty(unityFrameworkGuid))
            {
                project.SetBuildProperty(unityFrameworkGuid, "SWIFT_VERSION", "5.0");
                project.SetBuildProperty(unityFrameworkGuid, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "NO");
                project.AddFrameworkToProject(unityFrameworkGuid, "Network.framework", false);
                project.AddFrameworkToProject(unityFrameworkGuid, "CryptoKit.framework", false);
                project.AddFrameworkToProject(unityFrameworkGuid, "Security.framework", false);
            }

            string mainTargetGuid = project.GetUnityMainTargetGuid();
            if (!string.IsNullOrEmpty(mainTargetGuid))
            {
                project.SetBuildProperty(mainTargetGuid, "SWIFT_VERSION", "5.0");
                project.SetBuildProperty(mainTargetGuid, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "YES");
            }

            project.WriteToFile(pbxPath);
        }
    }
}
#endif

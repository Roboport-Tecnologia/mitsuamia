namespace Showcase.Tests;

/// <summary>Every page's flow, in the sidebar's order: a file per section.</summary>
internal static partial class Flows
{
    public static IEnumerable<Flow> All =>
        [
            .. Controls,
            .. Text,
            .. ImagesAndStatus,
            .. Containers,
            .. WindowsAndMenus,
            .. Keyboard,
            .. Files,
        ];
}

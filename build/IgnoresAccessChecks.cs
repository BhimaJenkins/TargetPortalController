// The game's assemblies are compiled against publicized copies. Like the old publicizer's "Unsafe" strategy,
// these tell Mono to skip visibility checks, so the private game members we use work at runtime.
#pragma warning disable CS0618
[assembly: System.Security.Permissions.SecurityPermission(System.Security.Permissions.SecurityAction.RequestMinimum, SkipVerification = true)]
[module: System.Security.UnverifiableCode]
#pragma warning restore CS0618

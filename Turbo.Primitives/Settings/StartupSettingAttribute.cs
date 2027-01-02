using System;

namespace Turbo.Primitives.Settings;

/// <summary>
/// A setting the admin panel shows but can't change; it stays in <c>appsettings.json</c> and the
/// environment. It is for what the panel itself stands on (the database it reads its overrides
/// from, the address it is served at, the silo), where a wrong value would lock staff out of the
/// panel that could put it right, and for what would give whoever may change settings the server
/// itself: a program it runs, a file or folder of it, and the address of an API a saved secret is
/// sent to. On a class, every setting of the section.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property)]
public sealed class StartupSettingAttribute : Attribute;

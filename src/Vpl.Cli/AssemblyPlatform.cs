using System.Runtime.Versioning;

// The command line tool is Windows only, and unlike the adapter this is true of the
// WHOLE assembly rather than half of it. The product creates Windows storage devices
// and drives the Windows iSCSI initiator - there is no part of this executable that
// means anything anywhere else.
//
// Declared here rather than by moving the target framework to net10.0-windows. The
// framework is set once in Directory.Build.props for every project, and changing it
// for this one would either fork that setting or drag Vpl.Core - which is pure and
// has a test saying so - onto a platform it does not need.
[assembly: SupportedOSPlatform("windows")]

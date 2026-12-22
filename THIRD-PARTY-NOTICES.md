# Third-party notices

Virtual Peripheral Lab is licensed under the GNU General Public License version 3 - see
[LICENSE](LICENSE). This file covers software written by other people that is redistributed
with it, and it exists because those licences ask for it: the MIT licence requires its
copyright notice and permission notice to travel with every copy of the software it covers, and
the LGPL requires its own text to travel with the libraries it covers.

Every licence below was read from the package on disk - its metadata, and its licence file
where it carries one - not from a label on a package listing. Where a claim is about what is or
is not inside a compiled assembly, it was checked in the assembly rather than assumed.

Last checked against the versions named here on 2026-12-15.

---

## Redistributed with the program

These are copied into the build output of `vpl.exe`, of `vpl-gui.exe` or of both, and go out with
any release.

### iSCSIConsole and DiskAccessLibrary

`ISCSI.dll` from the package ISCSI 1.5.6 - <https://github.com/TalAloni/iSCSIConsole>

`DiskAccessLibrary.dll` from the package DiskAccessLibrary 1.6.6 -
<https://github.com/TalAloni/DiskAccessLibrary>

Both programs carry both. They are what makes a virtual device: an iSCSI target that the tool
runs on `127.0.0.1` for the length of a run, and the disk behind it, held in memory.

> Copyright © Tal Aloni 2012-2024 (ISCSI)
>
> Copyright © Tal Aloni 2012-2025 (DiskAccessLibrary)
>
> Licensed under the GNU Lesser General Public License, version 3 or any later version
> (`LGPL-3.0-or-later`).

The LGPL version 3 is a set of permissions added on top of the GPL version 3, so it comes as two
texts. The GPL is [LICENSE](LICENSE), the same file that licenses this program, and the
additional permissions are [LICENSE-LGPL-3.0](LICENSE-LGPL-3.0). Both files are the texts
published at gnu.org, byte for byte, compared on 2026-12-14.

The LGPL asks that whoever receives the program can rebuild it with a modified version of the
library. This program is itself open source under the GPL version 3, so its full source is in
this repository and it builds against the two packages above by name and version. The source of
both libraries is at the addresses above. **That reading is not legal advice and nobody with a
licence to give it has been asked.**

### YamlDotNet 18.1.2

`YamlDotNet.dll` - <https://github.com/aaubry/YamlDotNet>

Both programs carry it. It reads scenario files and launch profiles.

The package declares its licence as `MIT` in its metadata and carries no licence file of its
own, so the text below is the MIT licence with the copyright the package declares.

> MIT License
>
> Copyright (c) Antoine Aubry and contributors
>
> Permission is hereby granted, free of charge, to any person obtaining a copy
> of this software and associated documentation files (the "Software"), to deal
> in the Software without restriction, including without limitation the rights
> to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
> copies of the Software, and to permit persons to whom the Software is
> furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all
> copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
> IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
> FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
> AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
> LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
> OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
> SOFTWARE.

### System.Management 10.0.16 and System.CodeDom 10.0.16

`System.Management.dll`, `System.CodeDom.dll` - <https://github.com/dotnet/runtime>

`System.Management` is carried by both programs and is how the tool asks Windows about disks,
partitions and volumes. `System.CodeDom` arrives with it, and only `vpl.exe` carries it as a file
of its own: the window's runtime already includes it.

MIT licensed. The packages declare `© Microsoft Corporation. All rights reserved.` and the licence
expression `MIT`, and each carries the `THIRD-PARTY-NOTICES.TXT` of the .NET runtime, which names
what the runtime itself incorporates.

### WPF-UI 4.3.0 and WPF-UI.Abstractions 4.3.0

`Wpf.Ui.dll`, `Wpf.Ui.Abstractions.dll` - <https://github.com/lepoco/wpfui>

Only `vpl-gui.exe` carries them. Both packages carry the same licence file, quoted here.

> MIT License
>
> Copyright (c) 2021-2025 Leszek Pomianowski and WPF UI Contributors. https://lepo.co/
>
> Permission is hereby granted, free of charge, to any person obtaining a copy
> of this software and associated documentation files (the "Software"), to deal
> in the Software without restriction, including without limitation the rights
> to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
> copies of the Software, and to permit persons to whom the Software is
> furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all
> copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
> IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
> FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
> AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
> LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
> OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
> SOFTWARE.

#### Components incorporated inside WPF-UI

WPF-UI ships its own `ThirdPartyNotices.txt` naming five components it incorporates. Four are
MIT and are therefore redistributed with it, and so with us:

| Component | Copyright | Licence |
|---|---|---|
| [sbaeumlisberger/VirtualizingWrapPanel](https://github.com/sbaeumlisberger/VirtualizingWrapPanel) 2.0.6 | (c) 2019 S. Bäumlisberger | MIT |
| [microsoft/fluentui-system-icons](https://github.com/microsoft/fluentui-system-icons) 1.1.242 | (c) 2020 Microsoft Corporation | MIT |
| [dotnet/wpf](https://github.com/dotnet/wpf) 8.0 | (c) .NET Foundation and Contributors | MIT |
| [microsoft/microsoft-ui-xaml](https://github.com/microsoft/microsoft-ui-xaml) 3.0 | (c) Microsoft Corporation | MIT |

**The fifth is Segoe Fluent Icons, and it is referenced rather than redistributed.** Its licence
does not grant the right to distribute the font to a third party, so whether it is inside the
binary is a question worth answering rather than assuming.

Checked in `Wpf.Ui.dll` itself on 2026-12-14: the embedded fonts are `FluentSystemIcons-Filled`
and `FluentSystemIcons-Regular`, both from the MIT-licensed fluentui-system-icons. The name
`Segoe Fluent Icons` occurs once, as a font family name in a fallback chain, which is a reference
to a font installed on the machine running the program. No Segoe font file is carried.

### The .NET runtime and the .NET desktop runtime

`Microsoft.NETCore.App` and `Microsoft.WindowsDesktop.App` - <https://github.com/dotnet/runtime>,
<https://github.com/dotnet/wpf>

A release built as one self-contained file carries the .NET runtime and its libraries inside it,
and the window carries the desktop runtime as well - that is WPF itself, which draws every window
the program opens. Five of WPF's own libraries travel beside the window rather than inside it:
`D3DCompiler_47_cor3.dll`, `PenImc_cor3.dll`, `PresentationNative_cor3.dll`,
`vcruntime140_cor3.dll` and `wpfgfx_cor3.dll`, each with Microsoft's own signature. MIT licensed,
© Microsoft Corporation and the .NET Foundation and Contributors. The version is whatever .NET
built the file, rather than a number written here - the bill of materials published beside each
release file names the exact one.

---

## Used to build and test, never redistributed

None of these end up in the program. They are listed because a reader auditing the dependency
list should be able to tell at a glance which side of the line each one falls on.

| Package | Licence | What it does |
|---|---|---|
| xunit.v3 4.0.4 | Apache-2.0 | Test framework |
| Microsoft.Testing.Platform 2.5.3, Microsoft.Testing.Platform.MSBuild 2.5.3, Microsoft.Testing.Extensions.Telemetry 2.5.3, Microsoft.Testing.Extensions.TrxReport.Abstractions 2.5.3 | MIT | The test host that xunit.v3 runs on |
| Microsoft.Bcl.AsyncInterfaces 10.0.16 | MIT | Arrives through xunit.v3 |

---

## Keeping this true

`PublicDocumentsTests` in `tests/Vpl.Structure.Tests` fails the build when a project under
`src/` references a package this file does not name. A notice file that quietly stops matching the
dependency list is worse than none, because it reads like a completed check.

That test sees the packages a project asks for by name, not the ones that arrive with them -
`DiskAccessLibrary`, `System.CodeDom` and `WPF-UI.Abstractions` above were found by listing what
the build resolves. Those are covered by `packaging/components.json`, the list every release is
built and described from: the release build compares it with everything each program actually
carries, in both directions, and `ReleaseRegisterTests` requires every entry in it to be named
here with its version.

What neither can do, said plainly so a green build is not read as more than it is: they compare
names and versions, not terms. Whether a licence still says what it said when somebody read
it, and whether a new version of a package changed what it incorporates, is a question for a
person.

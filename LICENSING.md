# Licensing

This document is written in ASD-STE100 Simplified Technical English.

Hyper-VMware has two licenses. You can use the code under one of them:

1. The GNU Affero General Public License, version 3 only (SPDX identifier `AGPL-3.0-only`).
2. A commercial license from the copyright holder.

Copyright (C) 2026 Neo-Desktop and the Hyper-VMware contributors.

## 1. The AGPL-3.0-only license

The full text is in [LICENSE](LICENSE). The license is version 3 only. The "or any later version" option does not apply.

With this license, you can use, study, change and distribute the code at no cost. These conditions apply:

- When you distribute the program or a changed version, you must give the full source code under the same license.
- When users use a changed version through a network, you must give those users the source code of your version (section 13).
- You must keep the copyright notices and the license notices. The About box of the application shows them.
- The program comes with no warranty.

This summary is not legal advice. If the summary and the [LICENSE](LICENSE) file are different, the LICENSE file is correct.

## 2. The commercial license

Get a commercial license when you cannot obey the AGPL-3.0-only conditions. For example:

- You put Hyper-VMware, or a part of it, in a closed-source product.
- You change Hyper-VMware and you do not want to publish the changes.
- Your company policy does not let you use AGPL software.

To ask for a commercial license, contact the copyright holder through the GitHub profile of [Neo-Desktop](https://github.com/Neo-Desktop). Do not put private data in a public issue.

## 3. Contributions

The copyright holder must be able to give the code under the two licenses. Thus, when you send a contribution (for example, a pull request), you agree to these terms:

- You give your contribution under the AGPL-3.0-only license.
- You also give the copyright holder (Neo-Desktop) a permanent, worldwide, no-cost, non-exclusive right to use, change, sublicense and distribute your contribution under other license terms, including a commercial license.
- You wrote the contribution, or you have the right to give it under these terms.

You keep the copyright of your contribution.

## 4. Third-party components

These components have their own licenses. Their licenses are compatible with the AGPL-3.0-only license.

| Component | License | Use |
|---|---|---|
| .NET runtime and `System.*` packages | MIT | The release files contain them. |
| LTRData.DiscUtils | MIT | Reads and writes ISO, UDF, VMDK and VHDX files. |
| usbipd-win | GPL-3.0 | A separate program. The user installs it. Hyper-VMware does not contain it. See [USB-PASSTHROUGH-DESIGN.md](docs/USB-PASSTHROUGH-DESIGN.md). |
| usbip-win2 | BSD-2-Clause | A separate program in the guest. Hyper-VMware does not contain it. |

The legacy Hyper-V integration services on the Guest Additions disc are Microsoft software. The AGPL-3.0-only license does not apply to them. See [GUEST-ADDITIONS.md](docs/GUEST-ADDITIONS.md).

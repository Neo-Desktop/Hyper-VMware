# New Virtual Machine Wizard and Easy Install

For the technical data (answer files, WMI calls, boot commands), see [EASY-INSTALL-DETAILS.md](EASY-INSTALL-DETAILS.md).

## 1. Overview

The New Virtual Machine wizard creates a virtual machine on the connected Hyper-V host. It has the same pages as the "Typical" path of the VMware Workstation wizard.

Easy Install installs the guest operating system without user input. The wizard reads the installer disc image (ISO file), finds the operating system and writes an answer disc. The answer disc gives the installer the language, the disk layout, the computer name and a user account.

| Guest operating system | Easy Install | Answer file |
|---|---|---|
| Windows 10, Windows 11 | Yes | `autounattend.xml` |
| Windows Server 2019, 2022, 2025 | Yes | `autounattend.xml` |
| Ubuntu Server 20.04 and later, Ubuntu Desktop 24.04 and later | Yes | cloud-init `user-data` with `autoinstall` |
| RHEL, Rocky Linux, AlmaLinux, CentOS Stream, Fedora Server or Everything | Yes | Kickstart `ks.cfg` |
| Debian, Fedora live discs, other Linux, other | No | None. Install the operating system in the console. |
| Windows XP, Server 2003, 2000, NT 4.0, 9x, MS-DOS | No | None. The wizard applies the legacy hardware. Refer to [Older operating systems](#older-operating-systems). |

### Older operating systems

Windows NT 4.0 Setup stops with a blue screen on a new processor if Hyper-V does not limit the processor functions. The wizard prevents this problem. When you select an old operating system, or when the wizard finds one on the disc, the wizard sets these values:

| Operating system | Processor compatibility | Memory | Disk |
|---|---|---|---|
| Windows XP, Windows Server 2003 | Off | 512 MB | 16 GB |
| Windows 2000 | Off | 512 MB | 8 GB |
| Windows NT 4.0 | On | 64 MB (increase after Service Pack 6a) | 2 GB |
| Windows 9x (95, 98, Me) | On | 256 MB | 2 GB |
| MS-DOS | On | 32 MB | 2 GB |

All of these operating systems also get generation 1 (BIOS), 1 processor, static memory, the boot disk on IDE 0:0 and a legacy network adapter. The legacy adapter is an emulated DEC 21140. These operating systems have a driver for it, but not for the synthetic adapter.

You can change each value on the Customize Hardware page. For a virtual machine that exists, select **Limit processor functions to run an older operating system** on the Processors page of the settings. The virtual machine must be off.

## 2. Open the wizard

Do one of these steps:

- Click **File > New Virtual Machine**.
- Push **Ctrl+N**.
- On the Home tab, click **Create a New Virtual Machine**.

## 3. Pages

| Page | Function |
|---|---|
| Guest Operating System Installation | Select the installer disc image, or select **I will install the operating system later**. The wizard reads the disc and shows the operating system that it found. You can select a different operating system in the list. |
| Easy Install Information | Type the full name, the user name and the password. For Windows, you can also type a product key and select the edition. This page shows only for Easy Install. |
| Name the Virtual Machine | Type the name and the folder on the host. |
| Select a Disk | Make a new virtual hard disk and type its maximum size, or select a virtual hard disk that is already on the host. A new disk is a dynamically expanding VHDX file. |
| Customize Hardware | Change the memory, the processors, the network switch, the legacy network adapter, the generation, Secure Boot, the virtual TPM and the processor compatibility for older operating systems. The wizard sets the recommended values for the operating system. |
| Ready to Create Virtual Machine | Examine the settings. Select or clear **Power on this virtual machine after creation**. |

Click **Finish** on any page to go to the end. The wizard checks all pages first. If a page has an error, the wizard shows that page.

## 4. Procedure: Create a virtual machine with Easy Install

1. Open the wizard.
2. Select **Installer disc image file (iso)**. Click **Browse** and select the ISO file.

   NOTE: The path must be a path on the Hyper-V host. For a remote host, Browse shows the files of the host. The wizard reads the file through the administrative share (`\\host\D$`).

3. Make sure that the wizard shows the correct operating system, and that **Use Easy Install** is selected.
4. Click **Next**.
5. Type the user name and the password two times. For Windows, select the edition. Click **Next**.
6. Type the name of the virtual machine. Click **Next**.
7. Type the disk size. Click **Next**.
8. Examine the hardware. Click **Next**.
9. Click **Finish**.

The wizard shows each step. When it completes, it opens the tab of the new virtual machine. The console shows the installation. The virtual machine restarts one or more times. Do not type in the console until the installation completes.

## 5. Procedure: Create an empty virtual machine

1. Open the wizard.
2. Select **I will install the operating system later**.
3. Select the operating system in the list. The wizard uses it for the recommended hardware.
4. Complete the other pages and click **Finish**.

The virtual machine gets an empty disk and an empty DVD drive. It does not start.

### 5.1 Create a virtual machine from an existing disk

1. Open the wizard.
2. Select **I will install the operating system later**. Select the operating system of the disk in the list.
3. On the Select a Disk page, select **Use an existing virtual hard disk**. Click **Browse** and select the file.
4. On the Customize Hardware page, select the generation that the operating system was installed with. A disk from a generation 1 virtual machine does not start in generation 2.
5. Complete the other pages and click **Finish**.

The file stays in its folder. If the creation fails, the wizard does not delete the file.

WARNING: Do not select a disk that a different virtual machine uses, or a disk that is the parent of a snapshot or of a linked clone. A change to a parent disk damages its child disks.

You can also use an existing disk with an installer disc. Then **Use Easy Install** must be off, because Easy Install erases the disk.

### 5.2 Virtual TPM

Windows 11 needs a TPM. The wizard selects the virtual TPM for Windows 11. For other operating systems, you can select it. The virtual machine must be generation 2.

The TPM uses a local key protector. Its keys are in the certificate store of the host. To start the virtual machine on a different host, copy the certificates of the guardian to that host first. See [VM-ENCRYPTION.md](VM-ENCRYPTION.md#5-key-protectors).

## 6. After the installation

The answer disc stays in the second DVD drive. Its file is `<location>\<name>\Easy Install\easy-install.iso`.

WARNING: For Windows, the answer disc contains the password in an encoded form. This encoding is not encryption. Remove the answer disc from the virtual machine and delete the file after the installation. For Linux, the answer disc contains only a SHA-512 hash of the password.

## 7. Troubleshooting

| Problem | Cause | Action |
|---|---|---|
| The wizard says "Cannot read the disc image". | The file is not on the host, or you have no access to the administrative share of the host. | Use a path on the host. For a remote host, make sure that you are an administrator of the host. |
| The Windows console stops at "Press any key to boot from CD or DVD". | The host was slow, and the keys came too late. | Push a key in the console. |
| The Ubuntu console shows the boot menu, and the installation does not start. | The GRUB menu came after the boot keys. | Type `c`, then `linux /casper/vmlinuz autoinstall ---`, `initrd /casper/initrd` and `boot`. |
| The Ubuntu installer asks "Continue with autoinstall?". | The kernel command line does not contain `autoinstall`. | Type `yes`. |
| Windows 11 Setup says that the computer does not meet the requirements. | The virtual machine has no virtual TPM, and the disc does not accept the setup bypass. | Turn on the virtual TPM in the virtual machine settings, then start the virtual machine again. |
| The creation fails. | A step on the host failed. The wizard shows the step and the cause. | Correct the cause and click **Back**, then **Finish**. The wizard removes the parts that it created before the error. |

## 8. Limits

- The number of processors and the memory have the limits of the host. See [VM-SETTINGS-ADVANCED.md](VM-SETTINGS-ADVANCED.md#21-processor-and-memory-limits).
- When the virtual TPM is off, Secure Boot is off or the memory is less than 4 GB, Windows 11 Easy Install turns off that check of Windows Setup.
- Easy Install for Debian is not available. The Debian installer reads an answer file only from a boot parameter or a changed installer disc.
- The answer disc is not removed automatically after the installation.

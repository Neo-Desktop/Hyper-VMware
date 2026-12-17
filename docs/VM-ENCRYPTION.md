# Virtual Machine Encryption and Restrictions

This document is written in ASD-STE100 Simplified Technical English.

The Access Control page of the settings dialog encrypts a virtual machine and puts restrictions on it. It has the layout of the VMware Workstation "Access Control" page. Hyper-V does these functions with a key protector, a virtual Trusted Platform Module (TPM), encryption of the saved state and shielding. For a summary, see the [user guide](USER-GUIDE.md#415-encrypt-or-shield-a-virtual-machine).

## 1. Requirements

- The virtual machine must be generation 2. Generation 1 has no Access Control page.
- The virtual machine must be off. While it runs, the page is read-only.
- The host must have the Host Guardian Service (HGS) client to make a key protector. Windows 10, Windows 11 and Windows Server with Hyper-V have it.
- Shielding needs secure boot. Turn it on at Options > Firmware.

## 2. Protection levels

| Level | Hyper-V settings | What it does |
|---|---|---|
| Not encrypted | No TPM, no state encryption, no shielding. | No protection. |
| Encrypted | TPM on, or state encryption on, or both. Needs a key protector for the TPM. | The guest can use BitLocker with the virtual TPM to encrypt its disks. Hyper-V encrypts the saved state and the live migration traffic. |
| Encrypted, restricted (shielded) | Shielding on. Hyper-V also keeps the TPM, the state encryption and secure boot on. | The host administrator cannot see into the virtual machine. The host blocks the console (VMConnect), PowerShell Direct, the debugger and some integration services. |

The library shows a lock on the icon of an encrypted or shielded virtual machine. The Home list has an Encryption column. The Virtual Machine Details show the level.

## 3. Parts of the page

| Part | Function |
|---|---|
| "This virtual machine is:" | Shows the level that the current values give. |
| Encrypt | Turns on the TPM and the state encryption. If there is no key protector, it adds a local key protector. |
| Remove Encryption | Turns off shielding, the TPM and the state encryption. The key protector stays. |
| Enable Trusted Platform Module (TPM 2.0) | Turns the virtual TPM on or off. When you turn it on and there is no key protector, the page adds a local key protector, as Hyper-V Manager does. |
| Encrypt the saved state and the live migration traffic | Turns the state encryption on or off. |
| Key protector | Shows the key protector type and its owner guardian. |
| Add Key Protector | Adds a new local key protector when you click OK or Apply. Available only when there is no key protector and the host has the HGS client. |
| Host text | Tells if the host is a guarded host, or if it keeps the keys in its own guardian store (local mode). |
| Enable restrictions (shielded virtual machine) | Turns shielding on or off. When you turn it on, the page also turns on the TPM and the state encryption, and you cannot turn them off until you turn off shielding. |

## 4. Procedures

### 4.1 Encrypt a virtual machine

1. Shut down the virtual machine.
2. Click VM > Settings, then Options > Access Control.
3. Click Encrypt.
4. Click OK.
5. In the guest, turn on BitLocker for the disks. The guest uses the virtual TPM.

### 4.2 Shield a virtual machine

1. Do the procedure in 4.1.
2. On Options > Firmware, make sure that secure boot is on.
3. On Options > Access Control, select "Enable restrictions (shielded virtual machine)".
4. Click OK.
5. After this, connect to the guest with Remote Desktop over the network. The console tab shows the summary only.

### 4.3 Remove the encryption

1. Shut down the virtual machine.
2. On Options > Access Control, click Remove Encryption.
3. Click OK.

Before you turn off the TPM, decrypt the BitLocker disks in the guest, or keep the BitLocker recovery key. Without the TPM, the guest cannot open its disks without the recovery key.

## 5. Key protectors

The key protector holds the keys of the virtual TPM and of the encrypted state. The owner guardian and the other guardians in the key protector can open it.

| Type | Meaning |
|---|---|
| Local key protector | The owner is a guardian in the guardian store of the host. The page makes the guardian "UntrustedGuardian" with self-signed certificates, as `Set-VMKeyProtector -NewLocalKeyProtector` does. |
| Guarded key protector | The key protector also grants access to one or more other guardians, for example the guardian of a Host Guardian Service. |
| Key protector (the type is not known) | The host has a key protector, but the HGS client cannot read it. |

Hyper-V does not let the dialog remove a key protector. The key protector stays when you remove the encryption.

### 5.1 Move an encrypted virtual machine to a different host

The new host must have the owner guardian, or be a guarded host that the key protector grants. To copy a local guardian to the new host:

1. On the old host, open the certificates of the local computer (`certlm.msc`).
2. In the store "Shielded VM Local Certificates", find the two certificates of the guardian: "Shielded VM Encryption Certificate (UntrustedGuardian)" and "Shielded VM Signing Certificate (UntrustedGuardian)".
3. Export each certificate with its private key to a PFX file. Use a strong password.
4. On the new host, import the two PFX files into the same store.

CAUTION: The PFX files open all the virtual machines of the guardian. Keep them in a safe location, and delete the copies after the import.

## 6. Troubleshooting

| Message | Cause | Remedy |
|---|---|---|
| "The TPM and shielding need a key protector, and this host cannot make one." | The host has no HGS client, or the dialog cannot read it. | On the host, install the HGS client (it is part of Hyper-V on Windows 10, Windows 11 and Windows Server), or run `Set-VMKeyProtector -VMName <name> -NewLocalKeyProtector`. Then open the dialog again. |
| "Cannot make a key protector: the Host Guardian Service client is not available on the host." | The namespace `root\Microsoft\Windows\Hgs` is not on the host. | Do the remedy above. |
| "... To change shielding, the virtual machine must be off and secure boot must be on." | Hyper-V refused the shielding change. | Shut down the virtual machine. Turn on secure boot. Try again, or run the `Set-VMSecurityPolicy` command in the message on the host. |
| The virtual machine does not start after a move. | The new host cannot open the key protector. | Do the procedure in 5.1. |
| The console shows the summary only. | The virtual machine is shielded. | Connect to the guest with Remote Desktop over the network. |

## 7. Limits

- The page does not add HGS guardians to a key protector. Use `Grant-HgsKeyProtectorAccess` on the host.
- The page does not configure the HGS client (local mode or HGS mode). Use `Set-HgsClientConfiguration` on the host.
- VMware asks for a password to encrypt a virtual machine. Hyper-V uses guardian certificates, so the page does not ask for a password.
- The Encryption column of the Home list refreshes each 5 seconds. In demo mode (`--demo`), it does not show the changes of the settings dialog.

# Hyper-V Replica

Hyper-V Replica keeps a copy of a virtual machine on a second Hyper-V server, the Replica server. The primary server sends the changes to the Replica server every 30 seconds, 5 minutes or 15 minutes. When the primary server is not available, you start the copy on the Replica server.

Hyper-VMware has two dialogs for Hyper-V Replica:

- **Edit > Replica Server Settings**: make the current host a Replica server, and select the primary servers that can send replication to it.
- **VM > Manage > Replication** (or "Manage replication..." on the summary page): enable replication, see the status, and do a test failover, a planned failover, a failover and reverse replication.

The "Replication" row in the details of the summary page shows the role, the state and the health of each virtual machine, for example "Primary, Replicating (Normal)".

For the design, the WMI methods and the plan for the remaining functions, see [REPLICATION-DETAILS.md](REPLICATION-DETAILS.md).

## Make a host a Replica server

1. In the library, select the host that keeps the copies.
2. Click Edit > Replica Server Settings.
3. Select "Enable this computer as a Replica server".
4. Select the authentication:
   - Kerberos (HTTP), port 80 by default. The servers must be in the same domain or in trusted domains. The data is not encrypted on the network.
   - Certificate-based (HTTPS), port 443 by default. Type the thumbprint of the server certificate. The data is encrypted.
5. Select the primary servers:
   - "Allow replication from any authenticated server" and a folder for the replica files, or
   - "Allow replication only from the specified servers". Click Add for each server. A name can have wildcards, for example `*.contoso.com`. Each server has its folder and an optional trust group.
6. Click Save.

NOTE: Windows Firewall blocks the Replica ports. On the Replica server, turn on the firewall rule "Hyper-V Replica HTTP Listener (TCP-In)" or "Hyper-V Replica HTTPS Listener (TCP-In)".

## Enable replication on a virtual machine

1. Make sure that the Replica server accepts replication from this server (see above).
2. Select the virtual machine and click VM > Manage > Replication.
3. Type the name of the Replica server.
4. Select the authentication and the port. They must agree with the Replica server settings.
5. Select the frequency, the number of additional hourly recovery points (0 to 24), and the hours between application-consistent (VSS) recovery points (0 for none).
6. Select when the initial copy starts: immediately, or at a time in the next 7 days.
7. Click Enable Replication.

The dialog then shows the status. The initial copy goes over the network.

## Test failover

A test failover makes a test virtual machine ("[name] - Test") from the latest recovery point on the Replica server. Replication continues. The test virtual machine has no network connection.

1. Connect to the Replica server and open Replication on the Replica virtual machine.
2. Click Test Failover.
3. Start the test virtual machine and do your tests.
4. Click Stop Test Failover. The test virtual machine is deleted.

## Planned failover

A planned failover moves the virtual machine to the Replica server without data loss, for example before maintenance of the primary server.

1. Shut down the virtual machine on the primary server.
2. Connect to the Replica server in the same window (File > Connect to Server), so that Hyper-VMware can do the steps there.
3. Open Replication on the primary virtual machine.
4. Select or clear "Reverse replication after the failover" and "Start the virtual machine on the Replica server after the failover". The dialog shows the steps.
5. Click Planned Failover and confirm.

Hyper-VMware sends the last changes, fails over the Replica virtual machine, reverses the replication and starts the virtual machine. For reverse replication, the original primary server must accept replication from the Replica server.

When Hyper-VMware is not connected to the Replica server, it does only the first step. Then connect to the Replica server and click Failover and Reverse Replication on the Replica virtual machine.

## Failover after a failure of the primary server

1. Connect to the Replica server and open Replication on the Replica virtual machine. The virtual machine must be off.
2. Click Failover and confirm. The virtual machine fails over to the latest recovery point.
3. Start the virtual machine and make sure that it works.
4. Click one of these:
   - Complete Failover: the failover becomes permanent and the other recovery points are deleted.
   - Cancel Failover (the virtual machine must be off): the changes since the failover are lost and the virtual machine becomes a Replica again.
   - Reverse Replication: when the original primary server is available again, the changes go to it.

## Other operations

- Pause and Resume stop and continue the replication of a primary virtual machine.
- Start Initial Replication starts a scheduled initial copy immediately.
- Remove Replication stops the replication. The virtual machine on the other server is not deleted.

A button that is not available tells the cause in its tooltip, for example "Shut down the virtual machine before a planned failover."

## Demo mode

With `--demo`, the sample virtual machine "Windows 11 Test" replicates to `hv-dr01.contoso.lab`. Connect to `hv-dr01` (File > Connect to Server) to see the Replica copy and to do a planned failover across the two hosts.

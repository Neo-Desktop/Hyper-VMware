#!/usr/bin/env python3
"""Hyper-VMware guest agent for Linux.

The agent talks to Hyper-VMware on the host over a Hyper-V socket (AF_VSOCK). It does not need
a network for this channel. Commands:

  daemon            Mount the shared folders of this virtual machine at /mnt/hgfs/NAME and keep
                    them current. Runs as root, from the hyper-vmware-agent service.
  send PATH...      Copy files and folders to the host. The host puts them in
                    Downloads\\Hyper-VMware\\<VM name>. Any user can run "hvm-send".
  status            Show the connection to the host and the shared folders.

The protocol is one JSON line for each request and response. See docs/SHARING.md in the
Hyper-VMware repository.
"""

import json
import os
import pwd
import socket
import subprocess
import sys
import time

VERSION = "1.0"
PROTOCOL_VERSION = 1
HOST_CID = 2                      # VMADDR_CID_HOST
SERVICE_PORT = 0x48564D57         # "HVMW". Hyper-V maps it to 48564d57-facb-11e6-bd58-64006a7986d3.
MOUNT_ROOT = "/mnt/hgfs"          # The same place as VMware shared folders.
CREDENTIALS = "/run/hyper-vmware/credentials"
POLL_SECONDS = 30
CHUNK = 128 * 1024


class AgentError(Exception):
    """An error that the agent shows to the user."""


class Connection:
    """One connection to the host. It sends requests and reads responses."""

    def __init__(self, timeout=10.0):
        """Connect to the agent service of the host.

        The environment variable HVM_AGENT_TCP=HOST:PORT connects over TCP instead. The tests use it.
        """
        test_address = os.environ.get("HVM_AGENT_TCP")
        if test_address:
            host, port = test_address.rsplit(":", 1)
            self.sock = socket.create_connection((host, int(port)), timeout=timeout)
            self.reader = self.sock.makefile("rb")
            return
        if not hasattr(socket, "AF_VSOCK"):
            raise AgentError("This Python has no AF_VSOCK support. Use Python 3.7 or later.")
        self.sock = socket.socket(socket.AF_VSOCK, socket.SOCK_STREAM)
        self.sock.settimeout(timeout)
        try:
            self.sock.connect((HOST_CID, SERVICE_PORT))
        except OSError as error:
            self.sock.close()
            raise AgentError(
                "Cannot connect to Hyper-VMware on the host (%s). Make sure that Hyper-VMware runs on the host "
                "and that the hv_sock kernel module is loaded." % error) from error
        self.reader = self.sock.makefile("rb")

    def close(self):
        """Close the connection."""
        self.reader.close()
        self.sock.close()

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.close()

    def request(self, message):
        """Send one request and give the response. A failed response raises AgentError."""
        self.sock.sendall(json.dumps(message, separators=(",", ":")).encode("utf-8") + b"\n")
        return self.read()

    def read(self):
        """Read one response line."""
        line = self.reader.readline(64 * 1024)
        if not line:
            raise AgentError("The host closed the connection.")
        response = json.loads(line)
        if not response.get("ok"):
            raise AgentError(response.get("error") or "The host refused the request.")
        return response

    def hello(self):
        """Tell the host about this guest. Give the host response."""
        return self.request({
            "op": "hello",
            "version": PROTOCOL_VERSION,
            "os": "linux",
            "osName": os_name(),
            "user": pwd.getpwuid(os.getuid()).pw_name,
            "dropFolder": drop_folder(),
            "agentVersion": VERSION,
        })

    def put(self, path, relative):
        """Send one file. Give the path of the file on the host."""
        size = os.path.getsize(path)
        self.request({"op": "put", "path": relative, "size": size})
        with open(path, "rb") as source:
            remaining = size
            while remaining > 0:
                block = source.read(min(CHUNK, remaining))
                if not block:
                    raise AgentError("%s became shorter during the copy." % path)
                self.sock.sendall(block)
                remaining -= len(block)
        return self.read().get("savedPath")


def os_name():
    """Give the PRETTY_NAME of /etc/os-release, or "Linux"."""
    try:
        with open("/etc/os-release", encoding="utf-8") as release:
            for line in release:
                if line.startswith("PRETTY_NAME="):
                    return line.split("=", 1)[1].strip().strip('"')
    except OSError:
        pass
    return "Linux"


def desktop_user():
    """Give the first normal user (UID 1000 to 59999), or None."""
    users = sorted((u for u in pwd.getpwall() if 1000 <= u.pw_uid < 60000), key=lambda u: u.pw_uid)
    return users[0] if users else None


def drop_folder():
    """Give the guest folder for files that the user drops on the console.

    The desktop of the user that runs the agent, or of the first normal user when root runs it.
    Hyper-V copies dropped files as root.
    """
    user = pwd.getpwuid(os.getuid())
    if user.pw_uid == 0:
        user = desktop_user() or user
    desktop = os.path.join(user.pw_dir, "Desktop")
    return desktop if os.path.isdir(desktop) else "/tmp/hyper-vmware-drops"


def current_mounts():
    """Give {mount point: source} for the CIFS mounts below MOUNT_ROOT."""
    mounts = {}
    with open("/proc/mounts", encoding="utf-8") as table:
        for line in table:
            fields = line.split()
            if len(fields) >= 3 and fields[2] in ("cifs", "smb3") and fields[1].startswith(MOUNT_ROOT + "/"):
                mounts[fields[1].replace("\\040", " ")] = fields[0].replace("\\040", " ")
    return mounts


def write_credentials(grant):
    """Write the SMB credentials file. Only root can read it."""
    os.makedirs(os.path.dirname(CREDENTIALS), mode=0o700, exist_ok=True)
    descriptor = os.open(CREDENTIALS, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(descriptor, "w", encoding="utf-8") as output:
        output.write("username=%s\npassword=%s\ndomain=%s\n" % (grant["account"], grant["password"], grant["domain"]))


def mount_share(share, hosts, log):
    """Mount one share at MOUNT_ROOT/NAME. Try each host address in order. Give True on success."""
    target = os.path.join(MOUNT_ROOT, share["name"])
    os.makedirs(target, exist_ok=True)
    owner = desktop_user()
    options = ["credentials=" + CREDENTIALS, "vers=3.0", "file_mode=0664", "dir_mode=0775",
               "uid=%d" % (owner.pw_uid if owner else 0), "gid=%d" % (owner.pw_gid if owner else 0)]
    if share.get("readOnly"):
        options.append("ro")
    for host in hosts:
        source = "//%s/%s" % (host, share["shareName"])
        result = subprocess.run(["mount", "-t", "cifs", source, target, "-o", ",".join(options)],
                                stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, timeout=30, check=False)
        if result.returncode == 0:
            log("Mounted %s at %s" % (source, target))
            return True
    log("Cannot mount %s from any host address (%s). The guest needs a network path to the host."
        % (share["shareName"], ", ".join(hosts)))
    return False


def unmount(target, log):
    """Unmount a shared folder and remove its empty mount point."""
    subprocess.run(["umount", "-l", target], check=False)
    try:
        os.rmdir(target)
    except OSError:
        pass
    log("Removed %s" % target)


def sync_shares(grant, log):
    """Make the mounts below MOUNT_ROOT match the grant of the host."""
    wanted = {os.path.join(MOUNT_ROOT, s["name"]): s for s in grant.get("folders", [])}
    mounted = current_mounts()
    for target, source in mounted.items():
        share = wanted.get(target)
        if share is None or not source.endswith("/" + share["shareName"]):
            unmount(target, log)
    if not wanted:
        return
    write_credentials(grant)
    mounted = current_mounts()
    for target, share in wanted.items():
        if target not in mounted:
            mount_share(share, grant.get("hosts", []), log)


def run_daemon():
    """Keep the shared folders current. Run until stopped."""
    if os.getuid() != 0:
        raise AgentError("The daemon must run as root, because it mounts the shared folders.")

    def log(text):
        print(text, flush=True)

    connected = None
    while True:
        try:
            with Connection() as connection:
                hello = connection.hello()
                if connected is not True:
                    log("Connected to the host as virtual machine \"%s\"." % hello.get("vmName"))
                    connected = True
                sync_shares(connection.request({"op": "shares"}).get("shares") or {}, log)
        except (AgentError, OSError, ValueError, subprocess.SubprocessError) as error:
            if connected is not False:
                log("Host not available: %s" % error)
                connected = False
        time.sleep(POLL_SECONDS)


def expand(paths):
    """Give (file, relative path) for each file in the paths. Folders keep their structure."""
    for path in paths:
        path = os.path.abspath(path)
        base = os.path.basename(path.rstrip("/")) or "root"
        if os.path.isdir(path):
            for folder, _, files in os.walk(path, followlinks=False):
                for name in sorted(files):
                    full = os.path.join(folder, name)
                    if os.path.isfile(full) and not os.path.islink(full):
                        yield full, base + "/" + os.path.relpath(full, path)
        elif os.path.isfile(path):
            yield path, base
        else:
            raise AgentError("%s is not a file or a folder." % path)


def run_send(paths):
    """Send files and folders to the host. Give the exit code."""
    if not paths:
        raise AgentError("Give one or more files or folders.")
    items = list(expand(paths))
    with Connection(timeout=None) as connection:
        hello = connection.hello()
        if not hello.get("guestToHost", True):
            raise AgentError("Copy to the host is off for this virtual machine in Hyper-VMware.")
        for full, relative in items:
            print("%s -> %s" % (full, connection.put(full, relative)))
    print("Sent %d files to the host." % len(items))
    return 0


def run_status():
    """Show the host connection and the shared folders. Give the exit code."""
    with Connection() as connection:
        hello = connection.hello()
        grant = connection.request({"op": "shares"}).get("shares") or {}
    print("Host connection: OK (virtual machine \"%s\", protocol %s)" % (hello.get("vmName"), hello.get("version")))
    print("Copy to the host: %s" % ("on" if hello.get("guestToHost") else "off"))
    print("Drop folder: %s" % drop_folder())
    folders = grant.get("folders", [])
    if not folders:
        print("Shared folders: none")
    for share in folders:
        mode = "read-only" if share.get("readOnly") else "read-write"
        print("Shared folder: %s/%s (%s)" % (MOUNT_ROOT, share["name"], mode))
    return 0


def main(argv):
    """Run a command. Give the exit code."""
    command = argv[1] if len(argv) > 1 else "status"
    try:
        if command == "daemon":
            run_daemon()
        elif command == "send":
            return run_send(argv[2:])
        elif command == "status":
            return run_status()
        elif command in ("-h", "--help", "help"):
            print(__doc__)
            return 0
        else:
            print("Unknown command: %s" % command, file=sys.stderr)
            print(__doc__, file=sys.stderr)
            return 64
    except AgentError as error:
        print("hyper-vmware-agent: %s" % error, file=sys.stderr)
        return 1
    except KeyboardInterrupt:
        return 130
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

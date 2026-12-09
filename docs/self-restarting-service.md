# Self-restarting Windows services

## Restart from the spawned process

To support self-restarting services, winsw exposes `WINSW_EXECUTABLE` environment variable into the forked process,
  which refers to the full path of *WinSW.exe* that's managing the service.
To restart the service from within, execute `%WINSW_EXECUTABLE% restart!`.
Note that you are invoking `restart!` command, not `restart` command.
This hidden command is a flavor of the `restart` operation,
  where winsw creates another winsw process in a separate process group,
  and restarts the service from there.

This additional indirection is necessary because WinSW will kill child processes recursively when it stops a service.
Windows Service Control Manager (SCM) doesn't provide the restart operation as an atomic operation either, so winsw implements restart by a sequence of stop and start.
The second winsw process in a separate process group ensures that winsw can survive this massacre to execute the start call.

`restart!` can run with a non-elevated token. The service account needs permission to query the service status, enumerate dependent services, and stop and start the service under its security descriptor.
For an account with only the permissions needed to restart the service, set `<autoRefresh>false</autoRefresh>` so a newer XML configuration does not trigger a service configuration update that requires additional permissions.

`restart!` returns as soon as the second WinSW process starts. The second process writes any stop or start failures to the wrapper log. If the account can stop the service but lacks permission to start it, the service stays stopped.

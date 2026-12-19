# BookDB.Data.MySql.Tests — running the MySQL/MariaDB tests

These tests run the MySQL provider against disposable `mysql:8.0` **and** `mariadb:11` containers started by
[Testcontainers](https://testcontainers.com/) — the provider must work on both engines. They need a reachable
Docker daemon.

- **No Docker?** The tests **skip** automatically and the rest of the suite stays green.
- **This project uses Docker Engine inside WSL, not Docker Desktop.**

With the daemon listening on TCP port 2375 inside WSL:

```powershell
$env:DOCKER_HOST = 'tcp://localhost:2375'
dotnet test BookDB.slnx
```

The daemon must listen on `0.0.0.0` inside WSL: WSL's localhost forwarding does not reach one bound to `127.0.0.1`.
CI runs these tests on Linux, where Docker is present.

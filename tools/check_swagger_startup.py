"""Smoke-test local .env discovery and Swagger environment gating without external services."""
import argparse
import os
from pathlib import Path
import shutil
import socket
import subprocess
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parents[1]


def check(dll, name, overrides, expected):
    with tempfile.TemporaryDirectory(prefix='netryxa-swagger-') as directory:
        root = Path(directory)
        project = root / 'api'
        project.mkdir()
        shutil.copyfile(ROOT / '.env.example', root / '.env')
        for filename in ['appsettings.json', 'appsettings.Development.json']:
            source = dll.parent / filename
            if source.exists():
                shutil.copyfile(source, project / filename)
        with socket.socket() as listener:
            listener.bind(('127.0.0.1', 0))
            port = listener.getsockname()[1]
        env = {key: value for key, value in os.environ.items()
               if '__' not in key and not key.startswith(('ASPNETCORE_', 'DOTNET_ENVIRONMENT'))}
        env.update(overrides)
        env['Keycloak__BaseUrl'] = 'https://keycloak.invalid'
        env['Kestrel__Endpoints__http__Url'] = f'http://127.0.0.1:{port}'
        with (root / 'startup.log').open('w+') as log:
            process = subprocess.Popen(['dotnet', str(dll)], cwd=project, env=env,
                                       stdout=log, stderr=subprocess.STDOUT)
            try:
                deadline = time.monotonic() + 30
                while True:
                    if process.poll() is not None:
                        log.seek(0)
                        raise AssertionError(f'{name}: API exited before startup:\n{log.read()[-4000:]}')
                    try:
                        with urlopen(f'http://127.0.0.1:{port}/health/live', timeout=1) as response:
                            if response.status == 200:
                                break
                    except (URLError, TimeoutError):
                        pass
                    if time.monotonic() >= deadline:
                        log.seek(0)
                        raise AssertionError(f'{name}: API startup timed out:\n{log.read()[-4000:]}')
                    time.sleep(0.1)
                for route in ['/swagger/index.html', '/openapi/all.json']:
                    try:
                        with urlopen(f'http://127.0.0.1:{port}{route}', timeout=5) as response:
                            status = response.status
                    except HTTPError as error:
                        status = error.code
                    assert status == expected, f'{name}: {route} returned {status}; expected {expected}'
                print(f'{name}: Swagger and OpenAPI return {expected}')
            finally:
                process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dll', type=Path, required=True)
    args = parser.parse_args()
    dll = args.dll.resolve()
    if not dll.is_file():
        parser.error('Build the API before running this check.')
    check(dll, 'Development discovered from parent .env', {}, 200)
    check(dll, 'Explicit Production overrides .env', {'DOTNET_ENVIRONMENT': 'Production'}, 404)
    check(dll, 'Explicit Swagger opt-in in Production',
          {'DOTNET_ENVIRONMENT': 'Production', 'Swagger__Enabled': 'true'}, 200)

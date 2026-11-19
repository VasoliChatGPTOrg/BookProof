"""Repository-scoped GitHub REST requests for trusted distribution jobs."""
import json
import os
from urllib.error import HTTPError
from urllib.request import Request, urlopen


class GitHub:
    def __init__(self):
        self.repository = os.environ['GITHUB_REPOSITORY']
        self.token = os.environ['GH_TOKEN']

    def request(self, path, method='GET', payload=None, *, file=None):
        host = 'uploads.github.com' if file else 'api.github.com'
        url = f'https://{host}/repos/{self.repository}/{path}'
        headers = {'Authorization': f'Bearer {self.token}', 'Accept': 'application/vnd.github+json',
                   'X-GitHub-Api-Version': '2022-11-28', 'User-Agent': 'BookProof-build'}
        data = None
        if payload is not None:
            headers['Content-Type'] = 'application/json'
            data = json.dumps(payload).encode()
        if file:
            headers.update({'Content-Type': 'application/octet-stream', 'Content-Length': str(file.stat().st_size)})
            with file.open('rb') as stream:
                return self.send(Request(url, data=stream, headers=headers, method=method))
        return self.send(Request(url, data=data, headers=headers, method=method))

    @staticmethod
    def send(request):
        try:
            with urlopen(request, timeout=300) as response:
                body = response.read()
                return json.loads(body) if body else None
        except HTTPError as error:
            # Keep GitHub's explanation (permissions, rulesets, rate limits) in the job log; the status code alone is ambiguous.
            detail = error.read().decode('utf-8', 'replace').strip() if error.fp else ''
            raise HTTPError(error.url, error.code, f'{error.reason}: {detail}' if detail else error.reason, error.headers, None) from error

    def pages(self, path, key=None):
        for page in range(1, 100_000):
            data = self.request(f'{path}?per_page=100&page={page}')
            items = data[key] if key else data
            yield from items
            if len(items) < 100:
                return
        raise RuntimeError('GitHub pagination did not terminate')

    def find(self, path):
        try:
            return self.request(path)
        except HTTPError as error:
            if error.code != 404:
                raise
            return None

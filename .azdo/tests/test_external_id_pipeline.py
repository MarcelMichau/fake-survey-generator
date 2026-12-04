"""External ID deployment guards; fake Azure CLI only, no Azure access."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
BASH = os.environ.get('BASH_EXECUTABLE') or shutil.which('bash')
SUBSCRIPTION = '00000000-0000-0000-0000-000000000001'


class PipelineStructureTests(unittest.TestCase):
    def test_only_manual_opted_in_runs_reach_the_delegated_agent(self):
        pipeline = (ROOT / '.azdo/pipelines/external-id-test.yml').read_text()
        self.assertIn('trigger: none\npr: none', pipeline)
        self.assertNotIn('schedules:', pipeline)
        self.assertIn("eq(variables['Build.Reason'], 'Manual')", pipeline)
        for parameter in ['deployTestTenant', 'subscriptionOfferConfirmed']:
            definition = pipeline.split(f'  - name: {parameter}\n')[1].split('  - name:')[0]
            self.assertIn('default: false', definition)
            self.assertIn(f'eq(parameters.{parameter}, true)', pipeline)
        self.assertNotIn('task: AzureCLI@', pipeline)
        self.assertIn('name: ${{ parameters.deploymentAgentPool }}', pipeline)
        self.assertIn('dependsOn: Validate', pipeline)


@unittest.skipUnless(BASH, 'Bash required for deployment guard tests')
class DeploymentGuardTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        directory = Path(self.temp.name)
        self.log = directory / 'commands.log'
        self.env = dict(os.environ, BUILD_REASON='Manual',
                        EXTERNAL_ID_DEPLOY_APPROVED='True', EXTERNAL_ID_OFFER_CONFIRMED='True',
                        AZURE_SUBSCRIPTION_ID=SUBSCRIPTION, EXTERNAL_ID_COUNTRY_CODE='FR',
                        COMMAND_LOG=self.log.as_posix())
        self.env['PATH'] = str(directory) + os.pathsep + os.environ['PATH']
        mock = directory / 'az'
        mock.write_text('''#!/usr/bin/env bash
set -euo pipefail
printf '%s\\n' "$*" >> "$COMMAND_LOG"
case "$*" in
  *'--query user.type'*) echo "${MOCK_ACCOUNT_TYPE:-user}" ;;
  *'--query state'*) echo "${MOCK_ACCOUNT_STATE:-Enabled}" ;;
  'group show '*) echo "${MOCK_GROUP:-rg-fake-survey-generator}" ;;
  'provider show '*) echo "${MOCK_PROVIDER:-Registered}" ;;
  'deployment sub create '*) exit "${MOCK_DEPLOY_EXIT:-0}" ;;
  *) exit 99 ;;
esac
''', newline='\n')
        mock.chmod(0o755)

    def run_script(self, **overrides):
        return subprocess.run([BASH, str(ROOT / '.azdo/scripts/deploy-external-id-test.sh')],
                              cwd=ROOT, env=dict(self.env, **overrides),
                              capture_output=True, text=True)

    def commands(self):
        return self.log.read_text() if self.log.exists() else ''

    def test_invalid_inputs_and_unapproved_runs_never_contact_azure(self):
        for override in [dict(BUILD_REASON='PullRequest'), dict(BUILD_REASON='Schedule'),
                         dict(EXTERNAL_ID_DEPLOY_APPROVED='False'),
                         dict(EXTERNAL_ID_OFFER_CONFIRMED='False'),
                         dict(AZURE_SUBSCRIPTION_ID='$(AZURE_SUBSCRIPTION_ID)'),
                         dict(EXTERNAL_ID_COUNTRY_CODE='UNSET')]:
            with self.subTest(override=override):
                self.assertNotEqual(self.run_script(**override).returncode, 0)
                self.assertEqual(self.commands(), '')

    def test_invalid_account_group_or_provider_prevents_creation(self):
        for override in [dict(MOCK_ACCOUNT_TYPE='servicePrincipal'),
                         dict(MOCK_ACCOUNT_STATE='Disabled'), dict(MOCK_GROUP='other'),
                         dict(MOCK_PROVIDER='NotRegistered')]:
            with self.subTest(override=override):
                self.assertNotEqual(self.run_script(**override).returncode, 0)
                self.assertNotIn('deployment sub create', self.commands())

    def test_deploys_only_the_standalone_template_in_europe(self):
        result = self.run_script()
        self.assertEqual(result.returncode, 0, result.stderr)
        commands = self.commands()
        self.assertEqual(commands.count('deployment sub create'), 1)
        self.assertIn(f'--subscription {SUBSCRIPTION}', commands)
        self.assertIn('--template-file infra/external-id-test.bicep', commands)
        self.assertIn('deployExternalIdTestTenant=true externalIdLocation=Europe', commands)
        self.assertIn('externalIdCountryCode=FR', commands)
        self.assertNotIn('group create', commands)
        self.assertNotIn('provider register', commands)
        self.assertNotIn('azd', commands)

    def test_deployment_failure_is_reported(self):
        self.assertEqual(self.run_script(MOCK_DEPLOY_EXIT='23').returncode, 23)


if __name__ == '__main__':
    unittest.main(verbosity=2)

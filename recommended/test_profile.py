import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from recommended.profile import build_profiles


class RecommendedProfileTest(unittest.TestCase):
    def test_portable_profiles(self):
        with tempfile.TemporaryDirectory() as directory:
            mac, win = build_profiles(Path(directory))
            for path, application in [(mac, 'dev.isolink.isolink'), (win, 'isolink')]:
                with self.subTest(platform=application), zipfile.ZipFile(path) as archive:
                    self.assertEqual(set(archive.namelist()), {'ApplicationInfo.json', 'ProfileInfo.json',
                                     'ApplicationIcon.png', 'metadata/AdvancedInfo.json', 'metadata/ProfilePreview.json'})
                    app = json.loads(archive.read('ApplicationInfo.json'))
                    profile = json.loads(archive.read('ProfileInfo.json'))
                    self.assertEqual(app['defaultProfileName'], profile['name'])
                    self.assertEqual(app['processOrBundleName'], application)
                    self.assertEqual(profile['applicationName'], application)
                    self.assertEqual(profile['additionalNativePluginNames'], ['MXIsolink'])
                    self.assertFalse(profile['macroCommands'] or profile['profileActions'])
                    mode, = profile['layout']['layoutModes']
                    workspace, = mode['workspaces']
                    self.assertEqual(mode['homeWorkspaceName'], workspace['name'])
                    pages = workspace['pressPages']
                    self.assertEqual([p['displayName'] for p in pages], ['Home', 'Recent', 'My devices', 'Quick grab'])
                    self.assertEqual(len({p['name'] for p in pages}), 4)
                    preview = json.loads(archive.read('metadata/ProfilePreview.json'))['buttonPages']
                    self.assertEqual([b['displayName'] for b in preview], [
                        'Recent', 'My devices', 'Quick grab', 'Add file', 'Isolink', 'Clipboard', 'Files', 'Photos', 'Capture'])
                    folders = '$MXIsolink___#DynamicFolder___DynamicFolder#Loupedeck.MXIsolinkPlugin.'
                    direct = '$MXIsolink___Loupedeck.MXIsolinkPlugin.'
                    self.assertEqual([b['actionName'] for b in preview], [
                        folders + 'Recent', folders + 'MyDevices', folders + 'QuickGrab',
                        direct + 'AddFile', folders + 'Isolink', folders + 'PasteClipboard',
                        direct + 'MyFiles', direct + 'MyPhotos', folders + 'QuickCapture'])
                    for index, page in enumerate(pages):
                        keys = page['controls']
                        self.assertEqual([k['controlId'] for k in keys], list(range(9)))
                        for position, key in enumerate(keys):
                            if index == 0:
                                self.assertEqual(key['pressAction'], preview[position]['actionName'])
                                self.assertTrue(key['pressAction'].startswith('$MXIsolink___'))
                            else:
                                self.assertEqual(key['pressAction'],
                                    '$MXIsolink___Loupedeck.MXIsolinkPlugin.RecommendedKey___' + str(index * 9 + position))

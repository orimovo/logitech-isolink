"""Build portable MX Creative Keypad profiles from public plugin assets only."""
import base64
import json
from pathlib import Path
import uuid
import zipfile

ROOT = Path(__file__).resolve().parents[1]
DEVICE = 'Loupedeck70'
PLUGIN = 'MXIsolink'
PLATFORMS = {'macOS': 'dev.isolink.isolink', 'Windows': 'isolink'}
HOME = [
    ('Recent', 'Recent', 'people'), ('My devices', 'MyDevices', 'devices'), ('Quick grab', 'QuickGrab', 'grab'),
    ('Add file', 'AddFile', 'add'), ('Isolink', 'Isolink', 'folder'), ('Clipboard', 'PasteClipboard', 'paste'),
    ('Files', 'MyFiles', 'files'), ('Photos', 'MyPhotos', 'photos'), ('Capture', 'QuickCapture', 'snip'),
]
FOLDERS = {'Recent', 'MyDevices', 'QuickGrab', 'Isolink', 'PasteClipboard', 'QuickCapture'}
LIVE_PAGES = ['Recent', 'My devices', 'Quick grab']


def action(name):
    folder = '#DynamicFolder___DynamicFolder#' if name in FOLDERS else ''
    return f'${PLUGIN}___{folder}Loupedeck.MXIsolinkPlugin.{name}'


def uid(name):
    return uuid.uuid5(uuid.NAMESPACE_URL, 'https://github.com/orimovo/logitech-isolink/recommended/' + name).hex.upper()


def typed(kind, **fields):
    return {'$type': f'Loupedeck.Service.{kind}, LoupedeckService', **fields}


def layout(kind, **fields):
    return typed('Devices.Loupedeck7Devices.ProfileLayout' + kind + '7', **fields)


def page(title, actions):
    controls = [layout('Control', controlId=index, pressAction=name, rotateAction=None)
                for index, name in enumerate(actions)]
    return layout('Page', name=uid(title), displayName=title, description=None, controls=controls)


def documents(application):
    profile_id = uid(application)
    app = typed('SupportedApplicationInfo', name=application, displayName='Isolink', description=None,
                deviceType=DEVICE, nativePluginName=None, hasNativePlugin=False, processOrBundleName=application,
                modes=[typed('ApplicationMode', name='main', parentModeName=None, displayName='Main')],
                defaultProfileName=profile_id, isEnabled=True)

    pages = [page('Home', [action(name) for _, name, _ in HOME])]
    for index, title in enumerate(LIVE_PAGES, start=1):
        pages.append(page(title, [action('RecommendedKey') + f'___{index * 9 + key}' for key in range(9)]))

    workspace = layout('Workspace', name=uid('workspace'), displayName='Isolink', description=None,
                       pressPages=pages, rotatePages=[])
    mode = layout('Mode', deviceType=DEVICE, modeName='main', parentModeName=None, actions=None,
                  dynamicButtonPages=None, dynamicEncoderPages=None, homeWorkspaceName=workspace['name'],
                  workspaces=[workspace])
    profile = typed('ApplicationProfile', name=profile_id, displayName='Isolink Recommended',
                    description='Home, Recent, My devices and Quick grab', deviceType=DEVICE, profileFlags='None',
                    applicationName=application, nativePluginName=None, hasNativePlugin=False,
                    additionalNativePluginNames=[PLUGIN], lastModifiedTimeUtc='2026-12-24T00:00:00Z',
                    profileSettings={'$type': 'Loupedeck.DictionaryNoCase`1[[System.String, System.Private.CoreLib]], PluginApi'},
                    layout=layout('', deviceType=DEVICE, profileFlags='None', layoutModes=[mode], folderPages=[]),
                    macroCommands=[], macroAdjustments=[], profileActions=[], profileCommands=[], profileAdjustments=[])

    # Only Home appears in the Options+ import preview. No ActionImages or
    # ActionIcons override the live key artwork or its status indicators.
    buttons = []
    for index, (label, name, key) in enumerate(HOME):
        image = (ROOT/'src'/'keys'/f'face-{key}.png').read_bytes()
        buttons.append(dict(controlId=index, actionName=action(name), displayName=label, description='',
                            image=base64.b64encode(image).decode('ascii')))
    return {'ApplicationInfo.json': app, 'ProfileInfo.json': profile,
            'metadata/AdvancedInfo.json': {'additionalPluginNames': [PLUGIN]},
            'metadata/ProfilePreview.json': {'buttonPages': buttons, 'encoderPages': []}}


def build_profiles(folder):
    folder.mkdir(exist_ok=True)
    paths = []
    for platform, application in PLATFORMS.items():
        path = folder / f'Isolink-Recommended-{platform}.lp5'
        docs = documents(application)
        entries = {name: json.dumps(value, indent=2).encode() for name, value in docs.items()}
        entries['ApplicationIcon.png'] = (ROOT/'metadata'/'Icon256x256.png').read_bytes()
        with zipfile.ZipFile(path, 'w') as archive:
            for name, data in entries.items():
                archive.writestr(zipfile.ZipInfo(name), data, compress_type=zipfile.ZIP_DEFLATED)
        with zipfile.ZipFile(path) as archive:
            if archive.testzip() or any(archive.read(k) != v for k, v in entries.items()):
                raise ValueError(f'Invalid profile archive: {path}')
        paths.append(path)
    return paths

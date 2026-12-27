'use strict';

// #518. The stated minimum is iOS 17, and no runner image carries its simulator. Install the requested runtime and give a family a device on it.
const {execFileSync} = require('node:child_process');

const DOWNLOAD_MS = 40 * 60 * 1000;

function download(version) {
  execFileSync('xcodebuild', ['-downloadPlatform', 'iOS', '-buildVersion', version], {stdio: 'inherit', timeout: DOWNLOAD_MS, killSignal: 'SIGKILL'});
}

/** The simulators of one iOS version only, so that a newer runtime cannot stand in for it. */
function inventory(version, families, simctl, install = download) {
  const read = (...what) => JSON.parse(simctl('list', ...what, 'available', '-j'));
  const find = () => read('runtimes').runtimes.find(({platform, version: installed}) =>
    platform === 'iOS' && (installed === version || installed.startsWith(version + '.')));
  let runtime = find();
  if (!runtime) {
    install(version);
    runtime = find();
  }
  if (!runtime) throw new Error('The simulator runtime of iOS ' + version + ' was not installed');
  const known = () => read('devices').devices[runtime.identifier] ?? [];
  for (const family of families.filter(name => !known().some(device => device.name.startsWith(name)))) {
    const types = runtime.supportedDeviceTypes.filter(type => type.productFamily === family);
    const type = types.find(({name}) => /^(?:iPhone SE|iPad mini)/.test(name)) ?? types[0];
    if (!type) throw new Error('iOS ' + runtime.version + ' supports no ' + family);
    simctl('create', type.name, type.identifier, runtime.identifier);
  }
  return {devices: {[runtime.identifier]: known()}};
}

module.exports = {inventory};

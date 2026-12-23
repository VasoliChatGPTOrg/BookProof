// Shared .NET metadata and release filenames are constrained by PE version components.
module.exports = (version, ref, sequence) => {
  const base = ref.startsWith('refs/tags/v') ? ref.slice('refs/tags/v'.length) : version;
  const parts = [...base.split('.'), String(sequence)];
  if (parts.length !== 4 || parts.some(part => !/^\d+$/.test(part) || Number(part) > 65534))
    throw new Error('Expected major.minor.patch.build with each component between 0 and 65534');
  return parts.map(Number).join('.');
};

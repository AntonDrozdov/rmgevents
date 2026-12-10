const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const cp = require('node:child_process');
const assert = require('node:assert/strict');
const images = ['rmgevents-frontend:1.5.3', 'rmgevents-corebackend:1.5.3'];
const payload = Buffer.from(Array.from({ length: 4096 }, (_, i) => i % 256));
const mode = process.argv[2];
if (mode === 'docker') {
  const args = process.argv.slice(3);
  if (args.includes('config') && args.includes('--images')) process.stdout.write(images.join('\r\n') + '\r\n');
  else if (args[0] === 'image' && args[1] === 'inspect') assert.deepEqual(args.slice(2), images);
  else if (args[0] === 'save') {
    assert.deepEqual(args.slice(1), images);
    fs.writeFileSync(path.join(process.env.TRANSFER_CHECK_DIR, 'save-args.json'), JSON.stringify(args));
    if (process.env.TRANSFER_CHECK_FAILURE === 'save') process.exit(1);
    fs.writeSync(1, payload);
  } else throw new Error('Unexpected Docker call');
} else if (mode === 'ssh') {
  const args = process.argv.slice(3);
  assert.equal(args.length, 2);
  assert.equal(args[0], 'root@45.12.237.102');
  assert(!args[1].includes('!IMAGES!'));
  assert(args[1].includes('chmod 600 $work/env/.env.smtp'));
  assert(args[1].includes('if [ -f $work/env/.env.smtp ]'));
  const validation = args[1].indexOf('docker compose --env-file .env -f docker-compose.yml config --images');
  const cleanup = args[1].indexOf('find /opt/rmgevents/deploy -mindepth 1');
  assert(validation >= 0 && cleanup > validation);
  assert(args[1].includes('test $(readlink -f /opt/rmgevents) = /opt/rmgevents'));
  assert(args[1].includes('if test -L /opt/rmgevents/env; then exit 1; fi'));
  assert(args[1].includes('if test -L /opt/rmgevents/deploy; then exit 1; fi'));
  assert(args[1].includes('-not -name docker-compose.yml -not -name .env -exec rm -rf -- {} +'));
  assert(args[1].includes('-not -name .env.ai -not -name .env.smtp -exec rm -rf -- {} +'));
  assert(args[1].includes('-not -name deploy -not -name env -not -path $work -exec rm -rf -- {} +'));
  const size = Number(args[1].match(/dd bs=1 count=(\d+)/)[1]);
  const received = fs.readFileSync(0);
  const config = received.subarray(0, size);
  assert.equal(config.length, size);
  const listed = cp.spawnSync('tar', ['-tf', '-'], { input: config });
  assert.equal(listed.status, 0, listed.stderr.toString());
  const expectedFiles = ['deploy/docker-compose.yml', 'deploy/.env'];
  if (process.env.TRANSFER_CHECK_AI === 'yes') expectedFiles.push('env/.env.ai');
  if (process.env.TRANSFER_CHECK_SMTP === 'yes') expectedFiles.push('env/.env.smtp');
  assert.deepEqual(listed.stdout.toString().trim().split(/\r?\n/).sort(), expectedFiles.sort());
  assert.equal(listed.stdout.toString().includes('env/.env.ai'), process.env.TRANSFER_CHECK_AI === 'yes');
  assert.equal(listed.stdout.toString().includes('env/.env.smtp'), process.env.TRANSFER_CHECK_SMTP === 'yes');
  fs.appendFileSync(path.join(process.env.TRANSFER_CHECK_DIR, 'ssh-ran'), 'once\n');
  if (process.env.TRANSFER_CHECK_FAILURE === 'save') { assert.equal(received.subarray(size).length, 0); process.exit(1); }
  assert.deepEqual(received.subarray(size), payload);
  if (process.env.TRANSFER_CHECK_FAILURE === 'ssh') process.exit(1);
} else {
  if (process.platform !== 'win32') throw new Error('This regression check exercises Windows CMD pipelines.');
  for (const [ai, smtp, failure] of [['yes', 'yes', ''], ['yes', 'no', ''], ['no', 'yes', ''], ['no', 'no', ''], ['yes', 'yes', 'save'], ['yes', 'yes', 'ssh']]) {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'rmg transfer check '));
    try {
      // CALL is only needed for the batch Docker test double at the non-pipeline inspect command.
      const script = fs.readFileSync(path.join(__dirname, '..', 'transfer-images.cmd'), 'utf8').replace(/^docker image inspect/gm, 'call docker image inspect');
      const deployDir = path.join(dir, 'deploy');
      const envDir = path.join(dir, 'env');
      fs.mkdirSync(deployDir);
      fs.mkdirSync(envDir);
      fs.writeFileSync(path.join(deployDir, 'transfer-images.cmd'), script);
      fs.writeFileSync(path.join(deployDir, '.env'), 'APP_VERSION=1.5.3\r\n');
      fs.writeFileSync(path.join(deployDir, 'docker-compose.yml'), 'services: {}\n');
      fs.writeFileSync(path.join(deployDir, 'email_settings.txt'), 'reference-only\n');
      fs.writeFileSync(path.join(deployDir, '.env.smtp.example'), 'reference-only\n');
      if (ai === 'yes') fs.writeFileSync(path.join(envDir, '.env.ai'), 'TEST_KEY=dummy\n');
      if (smtp === 'yes') fs.writeFileSync(path.join(envDir, '.env.smtp'), 'Smtp__Password=dummy\n');
      for (const command of ['docker', 'ssh']) fs.writeFileSync(path.join(dir, command + '.cmd'), `@"${process.execPath}" "${__filename}" ${command} %*\r\n`);
      const result = cp.spawnSync(process.env.ComSpec || 'cmd.exe', ['/d', '/v:off', '/c', 'deploy\\transfer-images.cmd'], {
        cwd: dir, input: '\r\n', timeout: 30000,
        env: { ...process.env, PATH: dir + path.delimiter + process.env.PATH, TRANSFER_CHECK_DIR: dir, TRANSFER_CHECK_AI: ai, TRANSFER_CHECK_SMTP: smtp, TRANSFER_CHECK_FAILURE: failure },
      });
      assert.equal(result.status, failure ? 1 : 0, result.stdout.toString() + result.stderr.toString());
      assert.equal(fs.readFileSync(path.join(dir, 'ssh-ran'), 'utf8'), 'once\n');
      assert.deepEqual(JSON.parse(fs.readFileSync(path.join(dir, 'save-args.json'))), ['save', ...images]);
      assert.equal(result.stdout.toString().includes('transferred successfully'), !failure);
      console.log(`PASS AI=${ai}, SMTP=${smtp}, failure=${failure || 'none'}`);
    } finally {
      if (path.dirname(path.resolve(dir)) !== path.resolve(os.tmpdir()) || !path.basename(dir).startsWith('rmg transfer check ')) throw new Error('Unexpected test cleanup path');
      fs.rmSync(dir, { recursive: true, force: true });
    }
  }
}

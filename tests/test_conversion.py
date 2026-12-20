"""Integration tests against the actual CLI. Python 3.8+, .NET SDK 8+; no pip/NuGet test dependencies."""
import os, re, subprocess, tempfile, unittest, zipfile, shutil
from pathlib import Path
from xml.etree import ElementTree as ET
ROOT = Path(__file__).resolve().parents[1]
FIX = ROOT/'tests'/'fixtures'
PAIRS = [(b'7\n', b'14\n'), (b'  \n', b''), (b'9\n', b'18\n')]
FORMATS = {'pcms2-ioi':'PCMS2','pcms2-polygon':'PCMS2','krsu':'KRSU','cats':'CATS','ejudge':'EJUDGE'}
TARGETS = ('KRSU','PCMS2','CATS','EJUDGE')

def run(*args):
    return subprocess.run(['dotnet',str(ROOT/'build'/'Program.dll'),*map(str,args)],
                          cwd=ROOT, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=60)
def read_package(path):
    with zipfile.ZipFile(path) as z:
        if z.testzip() is not None: raise AssertionError('CRC failure')
        return {n:z.read(n) for n in z.namelist() if not n.endswith('/')}
def inspect(files, fmt):
    """Independent assertions based on the actual output XML/CFG and file names."""
    result=[]; groups=[]
    if fmt == 'KRSU':
        x=ET.fromstring(files['testinfo.xml'])
        limits=(int(x.findtext('timelimit')), int(x.findtext('memorylimit')))
        groups=[(g.attrib['id'],int(g.attrib['points']),g.attrib.get('prereq','')) for g in x.findall('group')]
        for t in x.findall('test'):
            result.append((files[t.attrib['input']],files[t.attrib['output']],int(t.attrib['points'])))
        assert [t.attrib['groupid'] for t in x.findall('test')] == [groups[0][0],groups[0][0],groups[1][0]]
    elif fmt == 'CATS':
        x=ET.fromstring(next(v for n,v in files.items() if n.endswith('.xml') and '/' not in n)).find('Problem')
        limits=(int(float(x.attrib['tlimit'])*1000), int(x.attrib['mlimit'])*1024*1024)
        for t in x.findall('Test'):
            result.append((files[t.find('In').attrib['src']],files[t.find('Out').attrib['src']],int(t.attrib['points'])))
        groups=[(g.attrib['name'],int(g.attrib['points']),g.attrib.get('depends_on','')) for g in x.findall('Testset')]
        assert [g.attrib['tests'] for g in x.findall('Testset')]==['1-2','3']
    elif fmt == 'PCMS2':
        x=ET.fromstring(files['problem.xml']).find('./judging/script/testset')
        limits=(int(float(x.attrib['time-limit'].rstrip('s'))*1000),int(x.attrib['memory-limit']))
        for j,g in enumerate(x.findall('test-group'),1):
            groups.append((str(j),int(g.attrib['group-bonus'])+sum(int(t.attrib['points']) for t in g.findall('test')),g.attrib.get('require-groups','')))
            assert len(g.findall('test'))==(2 if j==1 else 1)
        for i,t in enumerate(x.iter('test'),1):
            result.append((files[f'tests/{i:02}'],files[f'tests/{i:02}.a'],int(t.attrib['points'])))
    else:
        cfg=dict(line.split(' = ',1) for line in files['problem.cfg'].decode().splitlines() if ' = ' in line)
        limits=(int(cfg['time_limit_millis']),int(cfg['max_vm_size'].rstrip('M'))*1024*1024)
        for id_, block in re.findall(r'group (\d+)\s*\{([^}]+)\}',files['valuer.cfg'].decode()):
            score=int(re.search(r'\bscore (\d+);',block).group(1))
            dep=re.search(r'requires (\d+);',block)
            groups.append((id_,score,dep.group(1) if dep else ''))
            start,end=map(int,re.search(r'tests (\d+)-(\d+);',block).groups())
            points=int(re.search(r'test_score (\d+);',block).group(1))
            for i in range(start,end+1):
                result.append((files[f'tests/{i:02}'],files[f'tests/{i:02}.a'],points))
    assert limits==(1500,67108864),limits
    assert result==[(a,b,5) for a,b in PAIRS], result
    assert len(groups)==2 and len({g[0] for g in groups})==2,groups
    assert [g[1] for g in groups]==[20,30],groups
    assert groups[1][2]==groups[0][0],groups

class ConversionTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if shutil.which('dotnet') is None:
            raise RuntimeError('Требуется .NET SDK 8+: dotnet не найден')
        subprocess.run(['dotnet','build',str(ROOT/'src'/'TaskParser'/'TaskParser.csproj'),'-c','Release','-o',str(ROOT/'build')],check=True, timeout=180)
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.root=Path(self.tmp.name)
    def tearDown(self): self.tmp.cleanup()
    def test_all_directions(self):
        for fixture,source in FORMATS.items():
            for target in TARGETS:
                if source==target: continue
                with self.subTest(fixture=fixture,target=target):
                    out=self.root/f'{fixture}-{target}.zip'
                    r=run(source,target,FIX/(fixture+'.zip'),out)
                    self.assertEqual(r.returncode,0,r.stdout+r.stderr)
                    inspect(read_package(out),target)
                    r=run(target,out,'--brief')
                    self.assertEqual(r.returncode,0,r.stdout+r.stderr)
    def test_reorder_noncontiguous_groups(self):
        for target in TARGETS:
            if target == 'KRSU': continue
            with self.subTest(target=target):
                out=self.root/(target+'.zip')
                r=run('KRSU',target,FIX/'krsu-reordered.zip',out)
                self.assertEqual(r.returncode,0,r.stdout+r.stderr)
                inspect(read_package(out),target)
    def test_invalid_does_not_replace_old_result(self):
        for fixture in ('missing-answer','missing-checker','wrong-format','broken'):
            with self.subTest(fixture=fixture):
                out=self.root/'existing.zip'
                out.write_bytes(b'previous result')
                r=run('PCMS2','KRSU',FIX/(fixture+'.zip'),out)
                self.assertEqual(r.returncode,1,r.stdout+r.stderr)
                self.assertEqual(out.read_bytes(),b'previous result')
                self.assertFalse(list(self.root.glob('.taskparser-*')))
                out.unlink()
                r=run('PCMS2','KRSU',FIX/(fixture+'.zip'),out)
                self.assertEqual(r.returncode,1,r.stdout+r.stderr)
                self.assertFalse(out.exists())
    def test_directory_and_case_insensitive_formats(self):
        source=self.root/'input with spaces'
        with zipfile.ZipFile(FIX/'pcms2-ioi.zip') as z: z.extractall(source)
        out=self.root/'result with spaces'
        r=run('pcms2','krsu',source,out)
        self.assertEqual(r.returncode,0,r.stdout+r.stderr)
        inspect({p.relative_to(out).as_posix():p.read_bytes() for p in out.rglob('*') if p.is_file()},'KRSU')
        r=run('PCMS2','KRSU',source,source/'inside.zip')
        self.assertNotEqual(r.returncode,0)
        self.assertFalse((source/'inside.zip').exists())
    def test_usage_and_same_filename(self):
        self.assertEqual(run().returncode,2)
        copy=self.root/'source.zip'
        shutil.copyfile(FIX/'pcms2-ioi.zip',copy)
        original=copy.read_bytes()
        self.assertNotEqual(run('PCMS2','KRSU',copy,copy).returncode,0)
        self.assertEqual(copy.read_bytes(),original)

if __name__=='__main__': unittest.main(verbosity=2)

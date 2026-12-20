"""Independent small, synthetic packages; no external dependencies."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
ROOT = Path(__file__).resolve().parent / 'fixtures'
ROOT.mkdir(exist_ok=True)
# 3 distinct input-answer pairs, including empty and whitespace-only values.
PAIRS = [(b'7\n', b'14\n'), (b'  \n', b''), (b'9\n', b'18\n')]
def archive(name, files, prefix=''):
    with ZipFile(ROOT / (name+'.zip'), 'w', ZIP_DEFLATED) as z:
        for n, body in files.items():
            z.writestr(prefix+n, body)
def sides(pattern_in, pattern_out):
    return {name: data for i, pair in enumerate(PAIRS, 1)
            for name, data in zip((pattern_in%i, pattern_out%i), pair)}
ioi = {'problem.xml': '''<problem id="sample"><judging><script type="%ioi">
<testset name="main" input-href="tests/##" answer-href="tests/##.a" time-limit="1.5s" memory-limit="67108864">
<test-group group-bonus="10"><test points="5"/><test points="5"/></test-group>
<test-group group-bonus="25" require-groups="1"><test points="5"/></test-group>
</testset></script></judging></problem>''', **sides('tests/%02d','tests/%02d.a')}
archive('pcms2-ioi',ioi)
archive('pcms2-polygon',{'problem.xml':'''<problem><names><name language="english" value="Sample"/></names>
<judging><testset name="tests"><time-limit>1500</time-limit><memory-limit>67108864</memory-limit><test-count>3</test-count>
<input-path-pattern>tests/%02d</input-path-pattern><answer-path-pattern>tests/%02d.a</answer-path-pattern>
<tests><test group="first" points="5"/><test group="first" points="5"/><test group="second" points="5"/></tests>
<groups><group name="first" points="20"/><group name="second" points="30"><dependencies><dependency group="first"/></dependencies></group></groups>
</testset></judging></problem>''', **sides('tests/%02d','tests/%02d.a')},'wrapped/')
archive('krsu',{'testinfo.xml':'''<testinfo><timelimit>1500</timelimit><memorylimit>67108864</memorylimit><runtype>2</runtype>
<group id="1" points="20"/><group id="01" points="30" prereq="1"/>
<test input="input01.txt" output="output01.txt" groupid="1" points="5"/>
<test input="input02.txt" output="output02.txt" groupid="1" points="5"/>
<test input="input03.txt" output="output03.txt" groupid="01" points="5"/></testinfo>''',**sides('input%02d.txt','output%02d.txt')})
archive('cats',{'sample.xml':'''<CATS version="1.5"><Problem title="Sample" tlimit="1.5" mlimit="64">
<ProblemStatement>Double</ProblemStatement>
<Test rank="1" points="5"><In src="tests/01.in"/><Out src="tests/01.out"/></Test>
<Test rank="2" points="5"><In>  \n</In><Out/></Test>
<Test rank="3" points="5"><In src="tests/03.in"/><Out src="tests/03.out"/></Test>
<Testset name="first" tests="1-2" points="20"/><Testset name="second" tests="3" points="30" depends_on="first"/>
</Problem></CATS>''', 'tests/01.in':PAIRS[0][0], 'tests/01.out':PAIRS[0][1], 'tests/03.in':PAIRS[2][0], 'tests/03.out':PAIRS[2][1]})
archive('ejudge',{'problem.cfg':'[problem]\nlong_name = "Sample"\ntime_limit_millis = 1500\nmax_vm_size = 64M\nuse_stdin = 1\nuse_stdout = 1\nuse_corr = 1\n',
'valuer.cfg':'group 1 { tests 1-2; score 20; test_score 5; }\ngroup 2 { tests 3-3; score 30; test_score 5; requires 1; }\n',**sides('tests/%02d','tests/%02d.a')})
# Noncontiguous groups in source XML; output must keep pairs together while reordering.
archive('krsu-reordered', {'testinfo.xml': '''<testinfo><timelimit>1500</timelimit><memorylimit>67108864</memorylimit>
<group id="a" points="20"/><group id="b" points="30" prereq="a"/>
<test input="input01.txt" output="output01.txt" groupid="a" points="5"/>
<test input="input03.txt" output="output03.txt" groupid="b" points="5"/>
<test input="input02.txt" output="output02.txt" groupid="a" points="5"/></testinfo>''', **sides('input%02d.txt','output%02d.txt')})
archive('missing-answer', {k:v for k,v in ioi.items() if k!='tests/02.a'})
archive('missing-checker', {**ioi, 'problem.xml':ioi['problem.xml'].replace('</script>', '<verifier><binary file="missing.exe"/></verifier></script>')})
archive('wrong-format', {'readme.txt':'not a problem'})
(ROOT/'broken.zip').write_bytes(b'not a zip')
print('Created 10 fixtures')

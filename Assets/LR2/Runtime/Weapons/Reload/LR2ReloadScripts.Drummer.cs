namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Drummer = @"
reload DRUMMER GL-6
variations 3
pivot 0 -8 -17
part crane DrumCrane pivot -2.79 -4.87 5
part drum DrumCylinder pivot 0 -0.34 5 on crane
part full LoaderFull pivot 0 -0.34 -2 on drum
part half LoaderHalf pivot 0 -0.34 -2 on drum
part near RoundsNear on half
part far RoundsFar on full
part s0 Spent0 on drum
part s1 Spent1 on drum
part s2 Spent2 on drum
part s3 Spent3 on drum
part s4 Spent4 on drum
part s5 Spent5 on drum
# bars of the loaders: upright when the drum is out
box full -2.6 -0.2 -9.3  -0.8 1.6 -7.5
box full -0.9 -1.3 -9.3  0.9 0.6 -7.5
box full 0.8 -2.3 -9.3  2.6 -0.5 -7.5
box half -1.7 1.4 -9.3  0.1 3.2 -7.5
box half 0 0.3 -9.3  1.8 2.2 -7.5
box half 1.7 -0.7 -9.3  3.5 1.1 -7.5

grip latch on gun  at -3.9 -4.4 -2.4    fingers 0.30 0.10 0.95   palm 0.95 -0.1 -0.2   thumb
grip rod   on drum at 0 -0.3 13.0       fingers 0.25 -0.95 -0.15   palm 0 0 -1         flat
grip bar   on full at 0.5 0.45 -8.9     fingers -0.03 -0.51 0.85   palm -0.54 -0.67 -0.45    wrap thumbat 0.95 45
grip bar3  on half at 1.4 2.0 -8.9      fingers -0.03 -0.51 0.85   palm -0.54 -0.67 -0.45    wrap thumbat 0.95 45
grip cup   on crane at 2.6 4.6 7        fingers 0.25 -0.1 0.95   palm -0.45 -0.85 0    flat curl 36 50 32
grip push  on gun  at -5.8 -1.6 6       fingers 0.35 0.35 0.87   palm 0.95 0.25 0      flat curl 40 56 34
grip wind  on drum at -4.2 3.7 5.5      fingers 0.55 0.25 0.80   palm 0.72 -0.68 0     wrap curl 35 45 30
grip away  body at -17 -9 4             fingers 0.45 0.45 0.77   palm 0.8 -0.5 -0.3   relaxed
grip pouch body at -19 -36 -12          fingers 0.35 -0.75 0.5   palm 0.8 0.4 0        relaxed

empty
gun 0     0 0 0       0 0 0
gun .05   -0.5 -1.5 0.5   -3 1 6
gun .11   -3 4 0      5 4 -4
gun .147  -4 5.5 -1    8 6 -10
gun .20   -5 5 -8     38 8 -6
gun .25   -5 5.5 -8   42 8 -5
gun .32   -4 4 -2     10 0 -8
gun .40   -4 7.5 6     2 -9 -10
gun .47   -4.5 8.7 7.5    0 -12 -8
gun .56   -4.5 8.2 7.5   1 -11 -10
gun .64   -4 7 3.5      3 -4 -14
@ab gun .70   -4 6.5 0    3 7 -14
@ab gun .76   -3.5 6.5 0  4 7 4
@c gun .68   -3.5 7.3 1    4 5 -24
@c gun .74   -4.2 6.5 0    3 5 15      # flicked shut without the hand
@c gun .78   -3.5 6.5 0  4 7 2
gun .88   -3.5 6.8 0  6 6 2
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .01 rest
left .095 .135 latch arc -3 -2 0
left .197 .215 rod hit arc -9 1 7 open .2
@b left .228 .236 rod hit arc 0 2 2 open .2
left .300 .305 pouch open .3
left .335 .585 bar
@ab left .665 .692 cup arc -4 1 0 open .3
@ab left .727 .745 push hit arc -3 -2 0 open .2
@c left .69 .735 away arc -5 2 0 open .3
left .80 .868 wind arc -3 3 0
left 1 1 rest arc -4 -2 0
crane .125 0 0 0   0 0 0 stop
crane out-.002 0 0 0   0 0 122 hit
crane .164 0 0 0   0 0 115
crane .18 0 0 0    0 0 122 stop
crane .692 0 0 0   0 0 122 stop
crane .727 0 0 0   0 0 0 hit
drum .80 0 0 0     0 0 0 stop
drum .855 0 0 0    0 0 50
drum bolt 0 0 0    0 0 60 hit
drum .97 0 0 0     0 0 0 jump
full .30 -32 24.7 -5.7  32 -32 19 jump
full .335 -32 24.7 -5.7  32 -32 19
full .41 -8 10 -13   6 12 -25
full .475 -0.8 1.2 -12   2 2 -14
full .505 0 0 -9.5  0 0 0 stop
full in-.008 0 0 -0.8 0 0 0 hit
full in+.012 0 0 0  0 0 0 hit
half .30 -32 24.7 -5.7  32 -32 19 jump
half .335 -32 24.7 -5.7  32 -32 19
half .41 -8 10 -13   6 12 -25
half .475 -0.8 1.2 -12   2 2 -14
half .505 0 0 -9.5  0 0 0 stop
half in-.008 0 0 -0.8 0 0 0 hit
half in+.012 0 0 0  0 0 0 hit
hide full 0
hide half 0
hide s0 0
hide s1 0
hide s2 0
hide s3 0
hide s4 0
hide s5 0
hide near .19
hide far .19
show s0 .19
show s1 .19
show s2 .19
show s3 .19
show s4 .19
show s5 .19
s0 .197 0 0 0 stop
s0 .222 0 0 -5
s1 .197 0 0 0 stop
s1 .224 0 0 -5
s2 .197 0 0 0 stop
s2 .226 0 0 -5
s3 .197 0 0 0 stop
s3 .223 0 0 -5
s4 .197 0 0 0 stop
s4 .227 0 0 -5
s5 .197 0 0 0 stop
s5 .225 0 0 -5
drop s0 .222 0.1 0 -1.3
drop s1 .224 -0.2 0.1 -1.2
drop s2 .226 -0.1 -0.1 -1.4
drop s3 .223 0.2 0.1 -1.3
drop s4 .227 -0.3 0 -1.1
drop s5 .225 0 -0.2 -1.5
show full .316
show near .316
show far .316
drop full .583 -1.4 0.5 -1.3
knock out -0.6 -0.3 0  -1 -2 5 5
knock .197 0 -0.8 -0.6  -4 0 0 6
knock in 0 0 0.9    -2.5 1.5 0 5.5
knock .583 0 0 -0.5  1.5 -1 0 6
knock .727 0.9 0.5 0  1.5 2.5 -7 4.5
knock bolt 0 -0.3 0  1 0 2 7
jolt in .12
jolt .727 .25

tac
gun 0     0 0 0       0 0 0
gun .08   -1 -1 0.5   -2 1 5
gun .18   -3.5 4.5 0  7 4 -6
gun .25   -4.5 5.5 -3  18 7 -9
@ac gun .32   -5 6 -6     33 8 -6
@b gun .31   -4.5 7 -7     44 6 -3        # steeper: they fall by themselves
gun .42   -4 6.3 2    8 -3 -9
gun .55   -4.5 8.6 7.5    0 -12 -8
gun .68   -4.5 8.2 7.5    1 -11 -10
@ab gun .78   -4 7 3      3 -2 -14
@ab gun .85   -2.5 5 0    4 5 3
@c gun .77   -3.5 7 2    3 2 -22
@c gun .842   -3.3 5.5 0    3 4 12
@c gun .88   -2 4 0    3 3 1
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .01 rest
left .16 .215 latch arc -3 -2 0
left .380 .385 pouch arc -4 -4 0 open .3
left .42 .695 bar3
@ab left .76 .785 cup arc -4 1 0 open .3
@ab left in in+.02 push hit arc -3 -2 0 open .2
@c left .78 .83 away arc -4 2 0 open .3
left 1 1 rest arc -4 -2 0
crane .205 0 0 0   0 0 0 stop
crane out-.002 0 0 0   0 0 122 hit
crane .27 0 0 0    0 0 114
crane .30 0 0 0    0 0 122 stop
crane .785 0 0 0   0 0 122 stop
crane in 0 0 0     0 0 0 hit
half .38 -35 23.5 -7.6  31 -32 17 jump
half .42 -35 23.5 -7.6  31 -32 17
half .50 -8 10 -13   6 12 -25
half .575 -0.8 1.2 -12   2 2 -14
half .61 0 0 -9.5  0 0 0 stop
half .645 0 0 -0.8 0 0 0 hit
half .67 0 0 0  0 0 0 hit
hide full 0
hide half 0
hide s0 0
hide s1 0
hide s2 0
hide s3 0
hide s4 0
hide s5 0
hide near .29
show s0 .29
show s1 .29
show s2 .29
s0 .295 0 0 0 stop
s0 .345 0 0 -5
s1 .30 0 0 0 stop
s1 .352 0 0 -5
s2 .305 0 0 0 stop
s2 .36 0 0 -5
drop s0 .345 0.1 0 -1.1
drop s1 .352 -0.2 0.1 -1.0
drop s2 .36 -0.1 -0.1 -1.2
show half .398
show near .398
drop half .693 -1.4 0.5 -1.3
knock out -0.6 -0.3 0  -1 -2 5 5
knock .645 0 0 0.8    -2.5 1.5 0 5.5
knock .693 0 0 -0.5  1.5 -1 0 6
knock in 0.9 0.5 0   1.5 2.5 -6 4.5
jolt in .22
";
    }
}

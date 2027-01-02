namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Millstone = @"
reload MILLSTONE MG-6
variations 3
pivot 0 -6 -19
part mag Magazine pivot 4.8 -13.6 8
part gate FeedGate pivot -0.6 2.95 2
part crank Crank pivot 0 -1.8 14.5
box mag -7 -18.6 7.05  -5.05 -9.4 8.95
box mag -2.6 -19 1  12 -7 15
box crank -5 -7.6 17.5  5 4.1 30

grip jug   on mag at -7.0 -13.8 8.0   fingers 0.20 0.20 0.96   palm 1 0 -0.1       wrap
grip strike on mag at -2.0 -17.6 8    fingers 0.50 0.25 0.83   palm 0.45 0.9 0     flat
grip slam  on gun at -3.6 3.9 2       fingers 0.55 -0.10 0.83   palm 0.1 -1 0      flat curl 34 46 28
grip barrels on crank at -2.2 4.1 18.6  fingers 0.70 0.05 0.71   palm 0.35 -0.94 0   wrap
grip barrels2 on crank at 3.0 4.0 18.6  fingers -0.33 -0.62 0.71   palm -0.80 -0.60 0   wrap
grip pouch body at -19 -36 -8         fingers 0.35 -0.75 0.5   palm 0.8 0.4 0      relaxed
hold jug

empty
gun 0     0 0 0       0 0 0
gun .055  0 -2.5 -1    -3 0 -3
gun .13   -3 6 -2      5 6 -24
gun .20   -4 12 -2      11 9 -38
gun .30   -3.5 8.5 -3     7 7 -31
@ab gun .42   -4 13.5 -2     13 10 -42
@c gun .41   -5 12 -1     9 11 -34
gun .52   -4 13 -2    12 10 -40
gun .60   -4.5 9.6 -4     6 8 -19
gun .69   -5.3 7 -7     2 1 10
gun .78   -4.5 5 -10.5    1 -7 28
gun .87   -4 4.5 -10.5     0 -7 28
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
elbow left .58 0 0 0
elbow left .66 -6 -8 0
elbow left .84 -6 -8 0
elbow left .95 0 0 0
left 0 .01 rest
left .10 out+.045 jug arc -3 -2 0
left .262 .275 pouch open .3
left .28 in+.012 jug
@b left .575 .58 strike arc -2 -3 0 open .1
@b left .60 .612 strike hit arc -1 -3 0 open .1
left .668 .685 slam hit arc -3 5 0 open .15
@ab left .765 .845 barrels arc -2 4 0
@c left .745 .785 barrels arc -2 4 0
@c left .825 .858 barrels2 arc -2 5 0
left .985 1 rest arc -4 -1 0
mag out-.02 0 0 0    0 0 0 stop
mag out 0 -1.4 0       0 0 -5
mag out+.02 -2 -6 0      2 0 6
mag out+.045 -6 -13 -1   5 0 20
mag .268 -17 -26 -10   -35 0 30 jump body
mag .28  -17 -26 -10   -35 0 30 body
mag .38  -9 -17 -2    8 0 20
mag .455 -2.5 -9 0     5 0 9
mag .49  0 -4.8 0      2 0 2
mag .512 0 -3.4 0     0 0 0 stop
mag in   0 0 0       0 0 0 hit
drop mag out+.045 -1.3 -1.2 0
show mag .274
gate out 0 0 0       0 0 0 stop
gate out+.02 0 0 0     0 0 -112
gate out+.04 0 0 0     0 0 -96
gate out+.06 0 0 0     0 0 -101 stop
gate .655 0 0 0      0 0 -101 stop
gate .668 0 0 0      0 0 0 hit
@ab crank .775 0 0 0      0 0 0 stop
@ab crank .845 0 0 0      0 0 78
@c crank .75 0 0 0      0 0 0 stop
@c crank .79 0 0 0      0 0 55      # two short pulls
@c crank .83 0 0 0      0 0 70 stop
@c crank .86 0 0 0      0 0 135
crank bolt 0 0 0      0 0 180 hit
crank .99 0 0 0      0 0 0 jump
knock out 0 0.8 0     1.5 0 -3 3
knock .505 0 0.4 0     0.8 0 1 5
knock in 0.4 2 0      3 1 4 3
@b knock .601 0 1.3 0    2 0 3 3.4
knock .668 0 -1.4 0     -2.5 0 2 3.4
knock bolt 0 -0.3 0     0.6 0 -4 4
jolt in .25
jolt .668 .15

tac
gun 0     0 0 0       0 0 0
gun .07   0 -2.2 -1    -3 0 -3
gun .20   -3 7 -2      6 6 -26
@ac gun .30   -4 11.5 -2      11 9 -38
@b gun .30   -5 12.5 -3      15 6 -45
gun .42   -3.5 9 -3     7 7 -32
@ab gun .60   -4 13 -2     12 10 -41
@c gun .60   -5 11.8 -1     9 11 -34
gun .70   -4 13.6 -2     13 10 -42
gun .80   -3.8 12 -2     11 9 -35
gun .88   -2.4 7.5 -1.6     7 6 -21
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .01 rest
left .18 out+.07 jug arc -3 -2 0
left .44 .455 pouch open .3
left .46 in+.02 jug
left 1 1 rest arc -4 -1 0
mag out-.03 0 0 0    0 0 0 stop
mag out 0 -1.4 0       0 0 -5
mag out+.035 -2 -6 0      2 0 6
mag out+.07 -6 -13 -1   5 0 20
mag .45 -17 -26 -10   -35 0 30 jump body
mag .46  -17 -26 -10   -35 0 30 body
mag .60  -8 -15 -2    8 0 18
mag .70 -1.8 -7.5 0     4 0 7
mag .765 0 -3.4 0     0 0 0 stop
mag in   0 0 0       0 0 0 hit
drop mag out+.07 -1.3 -1.2 0
show mag .455
knock out 0 0.8 0     1.5 0 -3 3
knock .755 0 0.4 0     0.8 0 1 5
knock in 0.4 1.8 0      3 1 4 3
jolt in .25
";
    }
}

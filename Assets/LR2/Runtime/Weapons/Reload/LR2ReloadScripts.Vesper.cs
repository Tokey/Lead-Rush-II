namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Vesper = @"
reload VESPER BR-7
variations 3
pivot 0 -3 -6
part mag Mag pivot 0 -4.4 4
part bolt Moving
box mag -1.7 -16.2 0.2  1.7 -5.5 7.6

grip grab  on mag at -1.75 -13.6 3.6  fingers 0.05 0.40 0.92   palm 1 0.05 0       wrap
grip heel  on mag at 0 -16.3 4        fingers 0.60 0.15 0.79   palm -0.1 1 0.05    flat curl 22 34 22 thumbat 2 0
grip fist  on mag at 0 -16.3 4.5      fingers 0.75 0.40 0.50   palm 0.5 -0.5 -0.7  fist
grip rack  on bolt at -3.6 2.0 16.9   fingers 0.55 0.40 0.73   palm 0.35 0 -0.9    hook curl 52 72 44 thumbat 2 0
grip near  on gun at -6.5 3.2 15   fingers 0.55 0.40 0.73   palm 0.35 0 -0.9    hook curl 52 72 44 thumbat 2 0
grip slap  on gun at -2.3 -0.6 0.6    fingers 0.06 0.34 0.94   palm 1 0 0.02       flat curl 22 34 22 thumbat 2 0
grip ready body   at -17 -4 9         fingers 0.35 0.35 0.9    palm 0.95 -0.2 0    flat curl 34 48 30 thumbat 2 0
grip pouch body   at -18 -36 -4       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
hold grab

empty
gun 0     0 0 0         0 0 0
gun .04   0.5 -1.4 0    -4 1 7
gun .10   -0.6 7.2 5.4  14 2 -30
@ac gun .145  -1.8 8.8 4.6  24 -3 -54     # thrown over on its side, hard: the heavy magazine flies out
@b gun .145  -0.2 9.0 4.8  22 2 -36
gun .21   -0.3 7.2 5.6  15 3 -33
gun .27   0.3 5.0 6.6   8 1 -25
gun .36   -0.6 8.6 5.0  21 4 -38
gun .44   -0.2 7.8 5.4  18 3 -35
gun .53   -0.4 8.8 5.0  21 3 -37
gun .61   -0.2 7.2 5.6  15 4 -32
@ab gun .68   -1.2 5.4 3.4  7 10 -26
@ab gun .755  -1.8 5.0 1.6  11 12 -31
@c gun .70   -0.6 7.0 5.4  15 6 -30
gun .86   -0.5 3.4 2.4  4 2 -12
gun 1     0 0 0         0 0 0   stop
right 0 1 rest
left 0 .006 rest
@ac left .20 .21 pouch open .15
@b left .105 out+.024 grab arc -2 -1 0
@b left .205 .212 pouch open .15
left .215 in+.014 grab
@ab left .535 .54 heel arc -2 -6 0 open .1
@ab left .562 .57 heel hit arc 0 -5 0 open .1
@c left .53 .535 fist arc -2 -6 0
@c left .558 .565 fist hit arc 0 -5 0
@c left .583 .588 fist arc 0 -3 0 
@c left .605 .612 fist hit arc 0 -2 0
@ab left .645 .65 near via arc -2 -1 0 open 0
@ab left .70 bolt-.016 rack arc -1 1 0 open 0
@c left bolt-.065 bolt-.06 ready via arc -3 1 0 open .2
@c left bolt bolt+.018 slap hit arc -3 0 0 open 0
left .94 1 rest arc -3 0 0 open .05
@ac mag out-.01 0 0 0      0 0 0 stop
@ac mag out+.008 0 -3 0   0 0 0
@ac mag out+.026 0 -9 -0.3  3 0 0
@b mag out-.008 0 0 0     0 0 0 stop
@b mag out+.006 0 -3 0    4 0 0
@b mag out+.024 -5 -9 -1  14 0 16
mag .209 -17.2 -21.0 -0.5  -42 0 18 jump body
mag .216 -17.2 -21.0 -0.5  -42 0 18 body
mag .285 -9 -14 -1.5    18 0 24
mag .345 -6 -10.5 -1    14 0 16
mag .395 -1.5 -8.5 -0.6 9 0 4
mag .43  0 -4.6 -0.1    2 0 0  stop
mag in-.018 0 -4.2 -0.1 1 0 0
mag in   0 -0.4 0       0 0 0 hit
mag .566 0 -0.4 0       0 0 0 stop
mag .570 0 0 0          0 0 0 hit
@ac drop mag out+.026 -0.7 -2.6 0.2
@b drop mag out+.024 -1.7 -1.8 0.1
show mag .212
bolt .68 0 0 0          0 0 0 stop
@ab bolt .752 0 0 -5    0 0 0 stop
@ab bolt bolt-.012 0 0 -5 0 0 0 stop
@c bolt bolt 0 0 0 0 0 0 stop
@ab bolt bolt+.005 0 0 0 0 0 0 hit
knock out 0 -0.5 0      -2 0 -4
knock .43 0 0.4 0       1 0 1.5 7
knock in 0 1.3 -0.2     3.4 -1 3 5
knock .566 0 1.5 0      3.4 0 3 5
@c knock .609 0 1.2 0   2.8 0 2.5 5
@ab knock .748 0 0 -1   1.5 1.2 0 6
@ab knock bolt 0.4 0.2 1.6 -2.8 -1.5 3.5 4.8
@c knock bolt 1.0 0.2 -1  2 2.5 5 5
jolt in .2
jolt .566 .2
jolt bolt .25

tac
gun 0     0 0 0         0 0 0
gun .06   0.5 -1.2 0    -3 1 6
gun .17   -0.4 7.6 5.6  16 2 -31
@ab gun .29   -0.6 8.6 5.0  20 2 -38
@c gun .29   0.2 9.4 4.9  27 0 -27
gun .41   0.3 6.0 6.2   11 2 -28
gun .58   -0.5 8.6 5.0  20 3 -38
gun .70   -0.2 7.8 5.4  17 3 -34
gun .82   -0.4 8.2 5.2  18 3 -35
gun .91   -0.3 4.4 3.2  8 1 -17
gun 1     0 0 0         0 0 0 stop
right 0 1 rest
left 0 .005 rest
left .175 out+.045 grab arc -2 -1 0
left .395 .405 pouch open .15
left .41 in+.02 grab
@ab left .85 .862 heel hit arc -1 -5 0 open .1
left 1 1 rest arc -4 0 0 open .05
mag out-.025 0 0 0      0 0 0 stop
mag out+.012 0 -3 0     4 0 0
mag out+.045 -5 -10 -1  14 0 15
mag .40 -17.2 -21.0 -0.5  -42 0 18 jump body
mag .412 -17.2 -21.0 -0.5  -42 0 18 body
mag .53  -8 -12.5 -1.5  17 0 21
mag .66  -1.5 -8.5 -0.6 9 0 4
mag .715 0 -4.6 -0.1    2 0 0  stop
mag .745 0 -4.3 -0.1    1 0 0
@ab mag in   0 -0.4 0   0 0 0 hit
@c mag in    0 0 0      0 0 0 hit
@ab mag .852 0 -0.4 0   0 0 0 stop
@ab mag .857 0 0 0      0 0 0 hit
drop mag out+.045 -1.6 -1.8 0.1
show mag .407
knock out 0 -0.5 0      -2 0 -3.5
knock .715 0 0.4 0      1 0 1.5 7
knock in 0 1.3 -0.2     3.4 -1 3 5
@ab knock .853 0 1.3 0  3 0 2.5 6
jolt in .2
";
    }
}

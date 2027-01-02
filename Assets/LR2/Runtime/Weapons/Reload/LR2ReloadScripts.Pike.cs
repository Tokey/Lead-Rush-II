namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Pike = @"
reload PIKE PDW-9
variations 3
pivot 0 -3 -6
part mag Mag pivot 0 -4 2
part bolt Moving
box mag -1.4 -20 -0.6  1.4 -6 4.4

grip grab  on mag at -1.5 -13.5 1.7   fingers 0.10 0.42 0.90   palm 1 0.05 0       wrap
grip heel  on mag at 0 -20.1 2        fingers 0.55 0.15 0.82   palm -0.1 1 0.05    flat curl 4 16 10 thumbat 2 0
grip rack  on bolt at -3.0 2.0 6.7    fingers 0.50 0.45 0.75   palm 0.35 0 -0.9    hook curl 52 72 44 thumbat 2 0
grip near  on gun at -6.0 3.4 5     fingers 0.50 0.45 0.75   palm 0.35 0 -0.9    hook curl 52 72 44 thumbat 2 0
grip over  body   at -13 2 20         fingers 0.45 0.55 0.7    palm 0.6 -0.7 -0.2  flat thumbat 2 0
grip chop  on gun at -3.0 2.9 3.0     fingers 0.28 0.30 0.90   palm 0.90 -0.30 0   flat thumbat 2 0
grip pouch body   at -18 -34 -3       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
hold grab

empty
gun 0     0 0 0         0 0 0
gun .05   0.5 -1.2 0    -4 1 7          # the wrist winds up
gun .12   -0.6 7.8 6    15 2 -34
gun .17   -1.5 8.8 5.5  23 -3 -52       # flicked over: the empty magazine flies out by itself
@b gun .17   -0.4 9.6 5.5  30 0 -34
gun .24   -0.2 7.4 6    16 3 -36
gun .31   0.3 5.4 6.8   10 1 -28
gun .41   -0.5 8.6 5.6  21 4 -40
gun .47   -0.2 7.8 6    18 3 -37
gun .55   -0.3 8.4 5.6  20 3 -38
gun .62   -0.4 7.6 5.8  16 4 -34
gun .69   -1.0 6.6 5.4  9 9 -30
gun .77   -1.4 6.2 4.4  13 10 -33
gun .87   -0.4 3.4 2.6  4 2 -12
gun 1     0 0 0         0 0 0   stop
right 0 1 rest
left 0 .008 rest
left .225 .235 pouch open .15
left .238 in+.012 grab
@ac left .575 .58 heel arc -2 -5 0 open .1
@ac left .598 .608 heel hit arc 0 -4.5 0 open .1
@b left .572 .576 heel arc -2 -5 0 open .1
@b left .590 .597 heel hit arc 0 -3.5 0 open .1
@b left .618 .625 heel hit arc 0 -3 0 open .1
@ab left .66 .665 near via arc -2 -1 0 open 0
@ab left .715 bolt-.018 rack arc -1 1 0 open 0
@c left .63 .636 near via arc -2 -1 0 open 0
@c left .685 bolt-.055 rack arc -1 1 0 open 0
@c left bolt-.022 bolt-.018 over via arc 0 1 0 open 0
@c left bolt bolt+.02 chop hit open 0
left .95 1 rest arc -4 0 0 open .05
mag out-.012 0 0 0      0 0 0 stop
mag out+.008 0 -2.6 0   0 0 0
mag out+.028 0 -9 -0.3  4 0 0
mag .234 -17.5 -19.1 2.6  -42 0 18 jump body
mag .24 -17.5 -19.1 2.6  -42 0 18 body
mag .30  -9 -14 -1      17 0 22
mag .37  -5.5 -11 -1    14 0 16
mag .435 -1.4 -8.5 -0.5 8 0 4
mag .47  0 -5 -0.1      3 0 0  stop     # its lips find the well
mag in   0 -0.35 0      0 0 0 hit
@ac mag .604 0 -0.35 0  0 0 0 stop
@ac mag .608 0 0 0      0 0 0 hit
@b mag .592 0 -0.35 0   0 0 0 stop
@b mag .596 0 0 0       0 0 0 hit
drop mag out+.028 -0.7 -2.8 0.2
show mag .236
bolt .69 0 0 0          0 0 0 stop
@ab bolt .77 0 0 -4.5   0 0 0 stop
@ab bolt bolt-.014 0 0 -4.5 0 0 0 stop
@c bolt .735 0 0 -4.5   0 0 0 stop
@c bolt bolt-.002 0 0 -4.5 0 0 0 stop
bolt bolt+.006 0 0 0    0 0 0 hit
knock out 0 -0.4 0      -2 0 -4
knock .47 0 0.3 0       0.8 0 1 7
knock in 0 1.0 -0.2     3 -1 3 5.5
@ac knock .600 0 1.1 0  2.6 0 2.5 6
@b knock .588 0 1.0 0   2.4 0 2 6
@b knock .614 0 0.8 0   2 0 2 6
@ab knock .765 0 0 -0.8 1.5 1 0 6
@c knock .733 0 0 -0.8  1.5 1 0 6
knock bolt 0.4 0.2 1.2  -2 -1.5 3 5.5
jolt in .2
jolt bolt .22

tac
gun 0     0 0 0         0 0 0
gun .07   0.5 -0.9 0    -3 1 6
gun .22   -0.5 7.2 6.2  15 2 -32
gun .345  -1.3 8.6 5.6  21 -2 -48
@b gun .345  -0.4 9.4 5.5  28 1 -33
gun .48   0.1 6.8 6.4   14 2 -32
@c gun .48   0.6 6.2 6.8   11 1 -28
gun .64   -0.4 8.4 5.6  20 3 -39
gun .78   -0.3 7.8 5.7  17 3 -35
gun 1     0 0 0         0 0 0 stop
right 0 1 rest
left 0 .005 rest
left .35 .36 pouch open .15
left .365 in+.025 grab
@ab left 1 1 rest arc -4 0 0 open .05
@c left .855 .87 heel hit arc -1 -4.5 0 open .1
@c left 1 1 rest arc -4 0 0 open .05
mag out-.012 0 0 0      0 0 0 stop
mag out+.008 0 -2.8 0   0 0 0
mag out+.022 0 -7 -0.2  3 0 0
mag .358 -17.5 -19.1 2.6  -42 0 18 jump body
mag .366 -17.5 -19.1 2.6  -42 0 18 body
mag .475 -8 -13 -1      16 0 20
mag .62  -1.4 -8.5 -0.5 8 0 4
mag .69  0 -5 -0.1      3 0 0  stop
mag in   0 0 0          0 0 0 hit
drop mag out+.022 -0.7 -2.9 0.2
show mag .361
knock out 0 -0.4 0      -2 0 -4
knock in 0 1.1 -0.2     3.2 -1 3 5.5
@c knock .860 0 0.9 0   2 0 2 6
jolt in .2
";
    }
}

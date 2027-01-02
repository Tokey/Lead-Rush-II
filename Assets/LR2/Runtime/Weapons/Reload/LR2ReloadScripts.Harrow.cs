namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Harrow = @"
reload HARROW LR-8
variations 3
pivot 0 -5 -19
part mag Mag pivot 0 -3 1
part bolt Moving pivot 0 1.8 0
box mag -1.6 -11.1 -3.8  1.6 -3.5 6

grip grab  on mag at -0.4 -11.1 1.4   fingers 0.95 0.10 0.30   palm -0.05 1 0.05   wrap     # the short box stands in the hand, seen from both sides
grip heel  on mag at 0 -11.2 1.5      fingers 0.60 0.15 0.79   palm -0.1 1 0.05    flat curl 22 34 22 thumbat 2 0
grip ball  on bolt right at 2.9 -2.5 -9.9  fingers -0.30 0.38 0.87  palm -0.93 0.25 -0.15  hook curl 62 86 55 thumbat 2 0
grip up    on bolt right at 3.5 -1.1 -9.9  fingers 0.09 0.49 0.87   palm -0.23 0.94 -0.15  hook curl 62 86 55 thumbat 2 0   # the same hand on the lifted handle
grip pouch body   at -24 -28 -18      fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
hold grab

empty
gun 0     0 0 0         0 0 0
gun .035  -2 5 1        -3 -2 8
gun .062  -5 8.5 10      -2 -6 20
gun .095  -5.4 8.2 8    5 -5 23
gun .15   -5.5 13.5 1 14 3 -28
gun .20   -5.2 14 1 17 3 -32
gun .27   -4.6 12 2 9 2 -24
gun .36   -5.6 14.5 1 17 4 -34
gun .44   -5.2 13 1.5 14 3 -30
gun .54   -5.5 14 1 17 3 -32
gun .62   -5.2 12.5 1.5 12 2 -26
gun .70   -5 8.4 5      -2 -6 16
gun .745  -4.8 8.0 8.5  1 -5 25
gun .80   -5.4 8.6 9.5  -2 -7 20
gun .838  -6.0 9.2 12  -6 -9 12     # the shoulder goes into it as the bolt goes home
gun .86   -5 8.4 10    -4 -6 20
gun .92   -3 5 1.4      1 -2 7
gun 1     0 0 0         0 0 0   stop
left 0 .07 rest
left .122 out+.03 grab arc -2 -1 0
left .215 .222 pouch open .15
left .225 in+.012 grab
@ab left .585 .59 heel arc -2 -6 0 open .1
@ab left .605 .612 heel hit arc 0 -5 0 open .1
@b left .628 .655 grab arc -3 0 0
@c left .58 .587 heel arc -2 -5 0 open .1
@c left .598 .603 heel hit arc 0 -4 0 open .1
@c left .617 .621 heel arc 0 -3 0 open .1
@c left .634 .640 heel hit arc 0 -3 0 open .1
left .72 1 rest arc -3 0 0 open .05
right 0 .005 rest
elbow right .03 0 0 0
elbow right .07 6 -10 0
elbow right .11 6 -10 0
elbow right .16 0 0 0
elbow right .68 0 0 0
elbow right .76 6 -10 0
elbow right .88 6 -10 0
elbow right .96 0 0 0
right .044 .048 ball arc 4 -2 0 open 0
right .066 .100 up open 0
right .135 .60 rest arc 4 0 0 open .05
right .70 .838 up arc 4 -2 -2 open 0
right bolt+.002 bolt+.014 ball hit open 0
right .955 1 rest arc 4 0 0 open .05
mag out-.022 0 0 0      0 0 0 stop
mag out+.004 0 -2.6 0   2 0 0
@ab mag out+.03 -5.5 -8.5 -1 12 0 15
@c mag out+.03 -8 -6 1   18 0 32
mag .219 -22.2 -16.5 -14.2  -42 0 18 jump body
mag .226 -22.2 -16.5 -14.2  -42 0 18 body
mag .265  -10 -9 2     16 0 22
mag .30  -8 -7 1      16 0 20
mag .38  -6 -6 0      14 0 14
mag .455 -2 -6 1    10 0 4
mag .495 0 -4.2 0.3     6 0 0   stop
mag .52  0 -3.8 0       3 0 0
mag in   0 -0.35 0      0 0 0 hit
@ab mag .608 0 -0.35 0  0 0 0 stop
@ab mag .612 0 0 0      0 0 0 hit
@c mag .600 0 -0.35 0   0 0 0 stop
@c mag .604 0 0 0       0 0 0 hit
@ab drop mag out+.03 -1.6 -1.6 0.1
@c drop mag out+.03 -2.4 -0.6 0.5
show mag .222
bolt .048 0 0 0         0 0 0 stop
bolt .066 0 0 0         0 0 55 stop
bolt .094 0 0 -8.5      0 0 55 hit
bolt .745 0 0 -8.5      0 0 55 stop
bolt .838 0 0 0         0 0 55 stop
bolt bolt+.002 0 0 0    0 0 0 hit
knock .066 0 0.3 0      1 0 3 6
knock .094 0 0.2 -1.6   3 -1 0 5
knock out 0 -0.5 0      -2 0 -3
knock .495 0 0.3 0      0.8 0 1 7
knock in 0 0.9 -0.2     2.4 -0.5 2 5.5
@ab knock .608 0 1.5 0  3 0 2.5 5
@c knock .600 0 1.2 0   2.6 0 2 5.5
@c knock .636 0 1.2 0   2.6 0 2 5.5
@b knock .645 0 -0.7 0  -1.6 0 -1.5 6
knock .838 0 0 1.4      -2 -0.6 0 5
knock bolt 0 -0.6 0     -1 0 -5 5
jolt .094 .15
jolt in .15
jolt .606 .12
jolt bolt .2

tac
gun 0     0 0 0         0 0 0
gun .06   0.3 -0.6 0.5  -3 0 6
gun .17   -5.2 9.6 0.4  13 3 -27
gun .245  -5.6 11 0     18 3 -33
gun .37   -4.6 8 2      9 2 -24
gun .50   -5.6 11 0     17 4 -34
gun .64   -5.2 10 0.6   14 3 -30
gun .80   -5.5 11 0     17 3 -32
gun .90   -3.2 6.4 1    10 2 -18
gun 1     0 0 0         0 0 0 stop
left 0 .005 rest
left .17 out+.045 grab arc -2 -1 0
left .37 .38 pouch open .15
left .385 in+.022 grab
@ab left .882 .892 heel hit arc -1 -5 0 open .1
left 1 1 rest arc -3 0 0 open .05
right 0 1 rest
mag out-.03 0 0 0       0 0 0 stop
mag out+.008 0 -2.6 0   2 0 0
@ab mag out+.045 -5.5 -8.5 -1 12 0 15
@c mag out+.045 -8 -6 1  18 0 32
mag .375 -22.2 -16.5 -14.2  -42 0 18 jump body
mag .387 -22.2 -16.5 -14.2  -42 0 18 body
mag .43  -10 -9 2     16 0 22
mag .48  -8 -7 1      16 0 20
mag .58  -6 -6 0      14 0 15
mag .69  -2 -6 1    10 0 4
mag .75  0 -4.2 0.3     6 0 0   stop
mag .785 0 -3.8 0       3 0 0
mag in   0 0 0          0 0 0 hit
@ab drop mag out+.045 -1.6 -1.6 0.1
@c drop mag out+.045 -2.4 -0.6 0.5
show mag .382
knock out 0 -0.5 0      -2 0 -3
knock .75 0 0.3 0       0.8 0 1 7
knock in 0 1.0 -0.2     2.6 -0.5 2.5 5.5
@ab knock .885 0 1.2 0  2.6 0 2 6
jolt in .2
";
    }
}

namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Ak74 = @"
reload AK-74N
overclip
variations 3
pivot 0 -3 -6
part mag Mag pivot 0 -2.2 2.4
part handle Charge

box mag -1.4 -23.2 1  1.4 -20.5 7.4
box mag -1.4 -20.5 -0.2  1.4 -18 8.6
box mag -1.4 -18 -1.4  1.4 -15.5 7.2
box mag -1.4 -15.5 -2.4  1.4 -13 5.9
box mag -1.4 -13 -3.1  1.4 -10.5 4.9
box mag -1.4 -10.5 -3.9  1.4 -8 4
box mag -1.4 -8 -4.8  1.4 -4.5 3.3

grip grab  on mag at -1.6 -16 2.9     fingers 0.10 0.48 0.86   palm 1 0.05 0       wrap
grip tear  on mag at -1.5 -11 0.4     fingers 0.10 0.36 0.93   palm 1 0.1 0        wrap
grip heel  on mag at 0 -23 4.2      fingers 0.50 0.35 0.80   palm -0.1 1 0.25    fist
grip chop  on gun at -0.6 -5.6 -5.2   fingers 0.75 0.10 0.65   palm 0.15 0.6 0.9   flat
grip rack  on handle at 4.8 -0.9 6.0   fingers 0.62 0.77 0.12   palm 0.20 0.00 -0.98   hook curl 62 88 58 thumbat 0.95 45
grip under on gun  at -5 -11 5   fingers 0.60 0.75 0.25   palm 0.6 -0.2 -0.75   relaxed curl 40 60 40
grip pouch body   at -17.5 -34 0   fingers 0.27 0.08 0.96   palm 0.89 0.35 -0.28   relaxed
hold grab

empty
clip .02 1
clip .065 0
gun 0      0 0 0   0 0 0
gun .03    0.8 -1.6 -0.4   -5 2 8
gun .08    -0.6 7.6 4.0   19 0 -36
gun .125   -0.8 8.6 3.6   23 1 -43
@ab gun .175   0.8 6.0 4.6   13 -1 -28        # flung: the rifle turns after the hand
@c gun .175   -0.4 9.0 3.4   27 1 -46
gun .26    0.8 4.4 5.2   7 0 -24
gun .345   -0.7 8.0 3.8   22 4 -43
gun .43    -0.3 7.2 4.0   18 4 -39
gun .50    -0.8 8.2 3.6   24 5 -45
gun .595   -0.3 7.0 3.9   18 3 -38
gun .67    -1.0 5.4 1.8   11 -3 22
gun .75    -4.1 4.6 4.4   17 2 44
gun .86    -3.9 4.8 4.4   18 3 46
gun .925   -2.0 0.6 0.8   3 1 12
gun 1      0 0 0   0 0 0 stop
right 0 1 rest
left 0 .006 rest
@ac left .078 out+.026 tear arc -2 -1 0
@b left out-.012 out+.006 chop hit arc -4 -2 0 open .1
left .205 .212 pouch open .3
left .218 in+.012 grab
@a left .572 .576 heel hit arc -2 -7 0 open .1
@a left .597 .601 heel hit arc 0 -5 0 open .1
@b left .572 .576 heel hit arc -2 -7 0 open .1
@c left .585 .592 grab
@a left .665 0.695 grab arc -2 0 0
@a left bolt-.12 bolt-.10 under via arc -2 -3 0 open .3
@a left bolt-.065 bolt-.012 rack arc 0 -2 0 open .35
@a left bolt+.012 bolt+.022 under via arc 1 -1 0 open .2
@a left .968 1 rest arc -3 -2 0 open .3
@b left .645 0.675 grab arc -2 0 0
@b left bolt-.12 bolt-.10 under via arc -2 -3 0 open .3
@b left bolt-.065 bolt-.012 rack arc 0 -2 0 open .35
@b left bolt+.012 bolt+.022 under via arc 1 -1 0 open .2
@b left .968 1 rest arc -3 -2 0 open .3
@c left .655 0.685 grab arc -2 0 0
@c left bolt-.12 bolt-.10 under via arc -2 -3 0 open .3
@c left bolt-.065 bolt-.012 rack arc 0 -2 0 open .35
@c left bolt+.012 bolt+.022 under via arc 1 -1 0 open .2
@c left .968 1 rest arc -3 -2 0 open .3
mag out-.014 0 0 0       0 0 0 stop
@ac mag out+.002 0 -0.8 0.8   24 0 0
@a mag out+.026 -6 -8.5 2   34 0 30
@c mag out+.026 -1.5 -8 4   40 0 6
@b mag out+.012 0 -1.2 1.5   28 0 0
@b mag out+.022 -0.3 -4.5 5.5    54 0 4
mag .214 -18.7 -19.3 3.6   -25 20 20 jump body
mag .22 -18.7 -19.3 3.6   -25 20 20 body
mag .285 -10 -14 -1    26 0 34
mag .33  -9 -10.5 0    34 0 10            # the hand turns the curved one the right way round
mag .40 -1.6 -5.4 1    33 0 5
mag .45 0 -1.3 0.5    25 0 0
mag .478 0 -0.5 0.2    21 0 0 stop
mag in   0 0 0         0 0 0 hit
@a drop mag out+.026 -2.2 -1.2 0.8
@c drop mag out+.026 -0.6 -2.4 1.4
@b drop mag out+.022 -0.2 -0.8 2.8
show mag .215
handle bolt-.072 0 0 0 stop
handle bolt-.022 0 0 -10.5 stop
handle bolt 0 0 0 hit
knock out 0.4 -0.6 -0.3  -2.6 0 -4
knock .474 0 0.4 0.3   -2.6 0 1.5 6
knock in 0 1.1 -0.9    4.4 -1.4 5 5.2
@ab knock .572 0 1.1 0  3 0 2 6
@a knock .597 0 0.9 0  2.4 0 2 6
@c knock .588 0 -0.9 0 -2.6 0 -2 5
knock bolt-.022 0 0 -1.5  2 0 1 6
knock bolt 0 0.3 1.6   -3.0 0 -4 5
jolt in .22
jolt bolt .27

tac
clip .04 1
clip .13 0
gun 0      0 0 0   0 0 0
gun .055   0.8 -1.2 -0.3   -4 2 7
gun .16    -0.6 7.2 4.2   18 0 -34
gun .24    -0.8 8.4 3.8   22 1 -41
gun .34    0.8 5.6 4.8   9 0 -26
gun .53    -0.6 7.6 4.0   20 4 -42
gun .70    -0.3 7.0 4.0   18 4 -38
gun .83    -0.8 8.0 3.7   23 5 -42
gun .90    -0.4 5.4 3   12 2 -25
gun 1      0 0 0   0 0 0 stop
right 0 1 rest
left 0 .01 rest
@ac left .15 out+.04 tear arc -2 -1 0
@b left out-.02 out+.012 chop hit arc -4 -2 0 open .1
left .37 .378 pouch open .3
left .385 in+.02 grab
left 1 1 rest arc -3 0 0
mag out-.024 0 0 0      0 0 0 stop
@ac mag out+.005 0 -0.8 0.8   24 0 0
@a mag out+.04 -6 -8.5 2   34 0 30
@c mag out+.04 -1.5 -8 4   40 0 6
@b mag out+.018 0 -1.2 1.5   28 0 0
@b mag out+.034 -0.3 -4.5 5.5    54 0 4
mag .38 -18.7 -19.3 3.6   -25 20 20 jump body
mag .388 -18.7 -19.3 3.6   -25 20 20 body
mag .50 -9.5 -13 -1     27 0 32
mag .57 -7 -9.5 0.2     33 0 10
mag .65 -1.2 -4.2 0.8   31 0 4
mag .70 0 -1.2 0.4    24 0 0
mag .733 0 -0.5 0.2    20 0 0 stop
mag in   0 0 0         0 0 0 hit
@a drop mag out+.04 -2.2 -1.2 0.8
@c drop mag out+.04 -0.6 -2.4 1.4
@b drop mag out+.034 -0.2 -0.8 2.8
show mag .382
knock out 0.4 -0.6 -0.3  -2.6 0 -4
knock .728 0 0.4 0.3    -2.6 0 1.5 6
knock in 0 1.1 -0.9    4.4 -1.4 5 5.2
jolt in .22
";
    }
}

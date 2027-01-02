namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        // belt gun: lid up, box off and down, a full one hooked in and struck home, the belt laid into the tray, lid slammed, handle pulled
        private const string Bulwark = @"
reload BULWARK G-80
variations 3
pivot 0 -4 -14
part mag Mag pivot 0 -4.5 6.5
part lid Cover pivot 0 3.0 6.4 sights
part belt Belt pivot -3.5 2.9 0
part bolt Moving
box lid -2.7 2.7 -16.2  2.7 4.3 6.4

grip latch  on lid  at 0 4.5 -12.5      fingers 0.80 -0.15 0.55   palm -0.1 -1 0        wrap thumbat 0.95 35
grip slam   on lid  at -0.9 4.6 -11.5   fingers 0.70 0.05 0.71    palm 0 -1 0           flat curl 34 48 30 thumbat 2 0
grip bang   on lid  at -0.3 4.6 -11     fingers 0.85 0.35 0.40   palm 0.45 -0.1 -0.9     fist
grip side   on mag  at -6.2 -10.5 1     fingers 0.05 0.35 0.94    palm 1 -0.1 0         wrap
grip corner on mag at -5.9 -10.8 -4.6  fingers 0.42 0.62 0.66    palm 0.78 -0.1 0.62   wrap
grip strike on mag  at -1.5 -17 0       fingers 0.80 0.10 0.60    palm -0.1 1 0         flat curl 22 34 22 thumbat 2 0
grip links  on belt at -3.4 3.4 -2      fingers 0.75 -0.45 0.48   palm 0.1 -0.9 -0.45   pinch
grip press  on gun  at 0.5 3.9 -2       fingers 0.80 -0.10 0.60   palm 0 -1 0           flat curl 22 34 22 thumbat 2 0
grip pouch  body    at -20 -40 -6       fingers 0.45 -0.75 0.45   palm 0.8 0.5 0        relaxed
grip knob   on bolt right at 5.9 -0.7 0.2  fingers -0.38 0.32 0.87   palm -0.90 0.10 -0.35  hook curl 66 86 55 thumbat 2 0
hold corner

empty
gun 0     0 0 0       0 0 0
gun .05   -4 0 7      -5 2 6
gun .085  -5 -1 10    -9 3 12
gun .125  -3 4 9      6 7 -20
gun .175  -2 6 9      12 8 -32
gun .225  -3.5 3.2 10  4 6 -22
gun .29  -2 6.4 9     13 8 -34
gun .37   -2.3 5.4 9.3 10 8 -30
gun .33   -3.5 3.8 10    5 5 -20
@ab gun .40   -1.2 8.2 8    17 10 -40
@ab gun .44   -3.4 4.0 9     8 8 -24
@ab gun .48   -1.4 7.8 8.5   16 9 -38
@c gun .40   -1.6 8.6 8  21 6 -34
@c gun .44   -3.6 4.4 9  10 6 -20
@c gun .48   -1.8 8.0 8  19 6 -32
gun .52   -2 6 8      12 8 -32
gun .575  -4 1 10     -4 4 4
gun .63   -5 -1 11    -10 3 13
gun .74   -5 -1 11    -9 3 12
gun .79   -6 1 10     2 -2 22
gun .84   -6 2 9      4 -4 27
gun .88   -5 1.5 8    3 -3 22
gun 1     0 0 0       0 0 0   stop
left 0 .01 rest
left .062 .088 latch arc -3 3 0
left .125 out+.03 side arc -5 1 0
left .215 .222 pouch open .15
left .224 .50 corner
left .525 .532 strike arc 0 -6 0 open .2
left in in+.012 strike arc 0 -7 0 hit open .1
@c left .565 .57 strike arc 0 -5 0 open .1
@c left .58 .587 strike hit open .1
@ab left .605 .675 links arc -6 2 0
@c left .617 .675 links arc -6 2 0
@ac left .695 .71 press arc 0 3 0 open 0
@ac left .735 .74 slam arc -2 3 0 open 0
@ac left .765 .775 slam hit open 0
@b left .74 .745 bang arc -4 5 0 open 0
@b left .765 .778 bang hit open 0
left .82 1 rest arc -5 -2 0 open .05
right 0 .775 rest
right .822 .872 knob arc 5 2 0
right .93 1 rest arc 4 1 0 open .05
mag out-.018 0 0 0      0 0 0 stop
mag out     0 -2.2 0    6 0 0
mag .175  -7 -9 -1    8 0 14
mag .219 -14.3 -33.1 2.0  -42 0 18 jump body
mag .224 -14.3 -33.1 2.0  -42 0 18 body
mag .265  -10 -9 1     2 0 26
mag .30   -7 -12 2     8 0 30
mag .345  -9 -4 1      -4 0 -8
mag .385  -6 -11 2     14 0 22
mag .42   -2 -2.5 2    2 0 -12
mag .455  -1 -7 1      14 0 14
mag .485  0 -1.6 0.6   4 0 -6
mag .50   0 -3.2 0     7 0 5
mag .52   0 -1.4 0      3 0 0   hit
mag in-.004 0 -2.6 0    6 0 -4
mag in+.004 0 0 0       0 0 0   hit
drop mag .175  -0.5 -1.3 -0.1
show mag .222
lid .062 0 0 0  0 0 0 stop
lid .088 0 0 0  -46 0 0
lid .10  0 0 0  -56 0 0 hit
lid .125 0 0 0  -51 0 0
lid .74  0 0 0  -52 0 0 stop
lid .768 0 0 0  0 0 0 hit
belt .10 0 0 0 0 0 0 stop
belt .125 -3 -2 0 0 0 50
hide belt .125
belt .219 -3.5 -5.5 0  0 0 92 jump
show belt .60
belt .605 -3.5 -5.5 0  0 0 92 stop
belt .64 -2.5 2.5 0  0 0 40
belt .675 0 0 0  0 0 0 stop
bolt .822 0 0 0 0 0 0 stop
bolt .865 0 0 -5 0 0 0 stop
bolt .873 0 0 -5 0 0 0 stop
bolt bolt+.004 0 0 0 0 0 0 hit
knock .10 0 0.3 0  2 0 1.5
knock out 0 -0.5 0  -1.5 0 -2
knock .50 0 0.3 -0.3  0.8 0 1 6
knock .345 0 0.7 0  1.5 0 2 7
knock .42 0 1.2 0  2.5 0 -3 7
knock .485 0 1.0 0  2 0 2.5 7
knock in 0 1.3 -0.2  3.2 0 3 5
@c knock .579 0 0.9 0  2.2 0 2 6
knock .768 0 -1.2 0  -4 0 -1.5 4.5
knock .84 0 0 -0.6  0 -0.8 0
knock bolt 0 0.2 -1.4  1.6 1 -2.5 5.5
jolt .768 .3
jolt out .12

tac
gun 0     0 0 0       0 0 0
gun .07   -5 -1 9     -8 3 11
gun .13   -5 -1 10    -9 3 13
gun .20   -3 4 9      7 7 -22
@ab gun .28   -2 6 9      12 8 -32
@c gun .28   -2.5 7 9     17 6 -27
gun .40   -3 5 10     8 7 -27
gun .52   -2 6.5 8    13 9 -33
gun .60   -2 6 8      12 8 -31
gun .67   -5 0 11     -7 3 9
gun .78   -5 -1 11    -10 3 13
gun .90   -4.5 -1 9   -7 2 11
gun 1     0 0 0       0 0 0 stop
left 0 .005 rest
left .085 .125 latch arc -3 3 0
left .20 out+.04 side arc -5 1 0
left .375 .385 pouch open .15
left .388 .565 corner
left .595 .60 strike arc 0 -6 0 open .2
left .622 .635 strike hit arc 0 -6 0 open .1
left .695 .785 links arc -6 2 0
left .815 .84 press arc 0 3 0 open 0
@ac left .885 .895 slam arc -2 3 0 open 0
@ac left in in+.008 slam hit open 0
@b left .885 .895 bang arc -2 4 0 open 0
@b left in in+.008 bang hit open 0
left 1 1 rest arc -5 -2 0 open .05
right 0 1 rest
mag out-.03 0 0 0      0 0 0 stop
mag out     0 -2.2 0    6 0 0
mag out+.04 -6 -9 -1    8 0 14
mag .375 -14.3 -33.1 2.0  -42 0 18 jump body
mag .388 -14.3 -33.1 2.0  -42 0 18 body
mag .43  -10 -9 1     2 0 26
mag .465  -6 -12 2     10 0 28
mag .495  -7 -5 1      -4 0 -8
mag .525  -2 -7 1       12 0 14
mag .55   -0.5 -2 1    2 0 -8
mag .565  0 -1.4 0      3 0 0   hit
mag .618  0 -1.4 0      3 0 0
mag .626  0 0 0         0 0 0   hit
drop mag out+.04  -0.5 -1.3 -0.1
show mag .38
lid .085 0 0 0  0 0 0 stop
lid .125 0 0 0  -46 0 0
lid .14  0 0 0  -56 0 0 hit
lid .17  0 0 0  -51 0 0
lid .895 0 0 0  -52 0 0 stop
lid in+.002 0 0 0  0 0 0 hit
belt .14 0 0 0 0 0 0 stop
belt .19 -3 -2 0 0 0 50
hide belt .19
belt .38 -3.5 -5.5 0  0 0 92 jump
show belt .69
belt .695 -3.5 -5.5 0  0 0 92 stop
belt .74 -2.5 2.5 0  0 0 40
belt .785 0 0 0  0 0 0 stop
knock .14 0 0.3 0  2 0 1.5
knock out 0 -0.5 0  -1.5 0 -2
knock .565 0 0.3 -0.3  0.8 0 1 6
knock .622 0 1.3 -0.2  3.2 0 3 5
knock in 0 -1.0 0  -3 0 -1.2 5
jolt .622 .25
";
    }
}

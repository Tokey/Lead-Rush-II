namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        // carbine, laid over Kinemation's clip: that one turns the gun, this one brings it before the eye and gives the left hand its work
        private const string Mk18 = @"
reload MK18
overclip
variations 3
pivot 0 -3 -6
part mag Mag pivot 0 -4 4
box mag -1.3 -17.5 0.8  1.2 -7 7.4

grip grab  on mag at -1.5 -12.5 4     fingers 0.10 0.42 0.90   palm 1 0.05 0       wrap
grip tear  on mag at -1.5 -9.5 3.4    fingers 0.10 0.30 0.95   palm 1 0.1 0        wrap
grip heel  on mag at 0 -17.9 4.5      fingers 0.55 0.15 0.82   palm -0.1 1 0.05    flat
grip slap  on gun at -2.1 -0.6 -1.4    fingers 0.14 0.06 0.99   palm 1 0 0.02        flat curl 20 32 20
grip press on gun at -2.0 0.2 -1.2     fingers 0.40 0.30 0.86   palm 0.9 0.02 -0.35   thumb
grip ready body   at -15 -6 -1         fingers 0.45 0.30 0.84    palm 0.85 -0.1 -0.3  relaxed curl 55 72 48
grip away  body   at -14 -22 4        fingers 0.35 0.2 0.9     palm 0.9 0.3 0      relaxed
grip pouch body   at -17 -34 -1   fingers 0.45 0.18 0.88   palm 0.80 0.36 -0.48   relaxed
hold grab

empty
clip .03 1
clip .10 0                            # the gun goes its own way, not the clip's
gun 0     0.0 0.0 0.0   0 0 0
gun .045  0.5 -1.2 0.0   -3 1 7         # a dip: the weight is taken into the right hand
gun .105  -0.2 7.6 6.6   15 1 -30
@b gun .135  -1.2 8.6 5.6   22 -2 -50       # whipped over: the magazine flies out by itself
gun .19   -0.2 8.6 6.1   21 3 -40
gun .27   0.5 5.6 7     10 1 -30
gun .36   -0.5 8.8 5.4   22 4 -40
@ac gun .42   -0.1 7.9 5.8   18 3 -36
@ac gun .47   -0.2 8.6 5.6   21 3 -38
@b gun .47   -0.7 8.6 5.6   17 4 -42
gun .56   -0.2 8.0 6.1   19 3 -36
gun .66   -0.3 6.3 6.0   14 4 -30
gun .76   -0.8 6.3 6.0   12 5 -27
gun .86   -0.5 4.4 4.1   7 2 -14
gun 1     0.0 0.0 0.0   0 0 0 stop
right 0 1 rest
left 0 .008 rest
@ac left .088 out+.028 tear arc -2 -1 0
@b left .095 .10 away via
left .235 .245 pouch open .3
left .247 in+.012 grab
@ab left .60 .605 heel arc -2 -5 0 open .1
@ab left .632 .645 heel hit arc 0 -4.5 0 open .1
@c left .585 .66 grab arc -3 0 0
@ab left bolt-.06 bolt-.054 ready via arc -2 0 0 open 0
@ab left bolt bolt+.022 slap hit arc -2 0 0 open .05
@c left bolt-.035 bolt+.03 press arc -4 0 0 open .2
left .965 1 rest arc -3 -1 0
mag out-.012 0 0 0     0 0 0 stop
@ac mag out+.006 0 -2.5 0   3 0 0
@ac mag out+.028 -4 -9 -1   14 0 14
@b mag out+.01 0 -2.5 0    0 0 0
@b mag out+.03 0 -8 -0.3   4 0 0
mag .243 -17.2 -21.8 -2.3   -15 30 20 jump body
mag .25 -17.2 -21.8 -2.3   -15 30 20 body
mag .345 -8 -13 -1     16 0 20
mag .43  -1.6 -9 -0.6  9 0 5
mag .47  0 -5.5 -0.2   5 0 1 
mag .492 0 -4.6 -0.1   1 0 0          # its lips find the well: a short stop
mag in   0 -0.3 0      0 0 0 hit
@ab mag .641 0 -0.3 0      0 0 0 stop
@ab mag .645 0 0 0     0 0 0 hit
@c mag .58 0 -0.5 0    0 0 0
@c mag .592 0 0 0      0 0 0 stop
@ac drop mag out+.028 -1.6 -1.8 0.1
@b drop mag out+.03 -0.5 -2.6 0.2
show mag .246
knock out 0 -0.4 0     -1.5 0 -3
knock .492 0 0.3 0     0.8 0 1 7
knock in 0 1.3 -0.2    3.5 -1 3 5.5
@ab knock .636 0 1.0 0 2.4 0 2 6
@c knock .59 0 -0.9 0  -2.4 0 -2 5
knock bolt 1.0 0.2 -1.2  2.2 2.5 5 5
jolt in .2
jolt bolt .25

tac
clip .05 1
clip .18 0
gun 0     0.0 0.0 0.0   0 0 0
gun .07   0.5 -0.8 0.0   -2 1 5
gun .20   -0.3 7.0 6.3   15 2 -29
@b gun .27   -0.7 8.1 5.6   17 -1 -42
@c gun .27   0.3 9.1 5.1   26 0 -26
gun .38   0.4 6.0 6.8   11 1 -28
gun .55   -0.2 7.9 5.9   18 3 -36
gun .74   -0.2 8.6 5.6   21 3 -37
gun .86   -0.3 7.0 5.7   16 2 -30
gun 1     0.0 0.0 0.0   0 0 0 stop
right 0 1 rest
left 0 .01 rest
left .165 out+.045 tear arc -2 -1 0
left .41 .425 pouch open .3
@ab left .43 in+.03 grab
@c left .43 in+.085 grab
left 1 1 rest arc -3 0 0
mag out-.025 0 0 0     0 0 0 stop
mag out+.01 0 -2.5 0   3 0 0
mag out+.045 -4 -9 -1  14 0 14
mag .42 -17.2 -21.8 -2.3   -15 30 20 jump body
mag .43 -17.2 -21.8 -2.3   -15 30 20 body
mag .575 -7 -12 -1     16 0 18
mag .69  -1 -7.5 -0.5  8 0 3
mag .765 0 -4.6 -0.1   1 0 0
mag in   0 0 0         0 0 0 hit
@c mag in+.05 0 -0.5 0  0 0 0
@c mag in+.07 0 0 0     0 0 0 stop
drop mag out+.045 -1.6 -1.8 0.1
show mag .426
knock out 0 -0.4 0     -1.5 0 -3
knock in 0 1.3 -0.2    3.5 -1 3 5.5
jolt in .2
@c knock in+.05 0 -0.8 0  -2 0 -2 6
";
    }
}

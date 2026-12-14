/* Userspace test harness for extracted, unmodified driver function bodies.
 * Mock WMI only: never opens a device or talks to firmware. */
#include <assert.h>
#include <errno.h>
#include <pthread.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <stdatomic.h>
typedef uint8_t u8;
typedef uint16_t u16;
typedef uint32_t u32;
struct mutex { pthread_mutex_t mutex; pthread_t owner; bool held; };
#define DEFINE_MUTEX(name) struct mutex name = { .mutex = PTHREAD_MUTEX_INITIALIZER }
static void mutex_lock(struct mutex *m) { assert(!pthread_mutex_lock(&m->mutex)); m->owner = pthread_self(); m->held = true; }
static void mutex_unlock(struct mutex *m) { m->held = false; assert(!pthread_mutex_unlock(&m->mutex)); }
#define lockdep_assert_held(m) assert((m)->held && pthread_equal((m)->owner, pthread_self()))
#define READ_ONCE(x) __atomic_load_n(&(x), __ATOMIC_RELAXED)
#define WRITE_ONCE(x, v) __atomic_store_n(&(x), (v), __ATOMIC_RELAXED)
#define GENMASK(h, l) ((0xffffffffu >> (31 - (h))) & (0xffffffffu << (l)))
#define FIELD_PREP(mask, val) (((u32)(val) << __builtin_ctz(mask)) & (mask))
#define container_of(ptr, type, member) ((type *)((char *)(ptr) - offsetof(type, member)))
#define swab16(v) __builtin_bswap16(v)
#define ACPI_FAILURE(status) ((status) != 0)
#define ACPI_TYPE_BUFFER 3
struct wmi_device { int id; };
struct device { struct device *parent; void *data; };
static void *dev_get_drvdata(struct device *dev) { return dev->data; }
enum led_brightness { LED_OFF, LED_HALF, LED_FULL };
struct led_classdev { struct device *dev; enum led_brightness brightness; };
struct acpi_buffer { size_t length; void *pointer; };
union acpi_object { int type; struct { int type; size_t length; void *pointer; } buffer; };
enum hwmon_sensor_types { hwmon_fan, hwmon_pwm, hwmon_other };
enum { hwmon_fan_input, hwmon_fan_label, hwmon_pwm_input };
#include "driver_types.h"
static atomic_int calls, violations, failures, bad_response, allocations, fail_after;
static bool pending;
static u16 pending_command;
static long plan = 2;
static u32 colors[8];
static void pause_transaction(void) { struct timespec t = { .tv_nsec = 10000 }; nanosleep(&t, NULL); }
static int wmidev_block_set(struct wmi_device *wdev, int instance, struct acpi_buffer *input)
{
    (void)wdev; (void)instance;
    struct excalibur_wmi_args *args = input->pointer;
    assert(input->length == 32);
    atomic_fetch_add(&calls, 1);
    int remaining = atomic_load(&fail_after);
    if (remaining > 0 && atomic_fetch_sub(&fail_after, 1) == 1) return 1;
    if (atomic_exchange(&failures, 0)) return 1;
    if (pending) atomic_fetch_add(&violations, 1);
    if (args->a0 == EXCALIBUR_READ) { pending = true; pending_command = args->a1; }
    else if (args->a1 == EXCALIBUR_POWERPLAN) plan = args->a2;
    else if (args->a1 == EXCALIBUR_SET_LED) colors[args->a2] = args->a3;
    else assert(false);
    pause_transaction();
    return 0;
}
static union acpi_object *wmidev_block_query(struct wmi_device *wdev, int instance)
{
    (void)wdev; (void)instance;
    assert(pending);
    pending = false;
    union acpi_object *object = calloc(1, sizeof(*object) + sizeof(struct excalibur_wmi_args));
    atomic_fetch_add(&allocations, 1);
    struct excalibur_wmi_args *out = (void *)(object + 1);
    object->buffer.type = ACPI_TYPE_BUFFER;
    object->buffer.length = sizeof(*out);
    object->buffer.pointer = out;
    if (pending_command == EXCALIBUR_GET_HARDWAREINFO) { out->a4 = 2345; out->a5 = 3456; }
    else if (pending_command == EXCALIBUR_POWERPLAN) out->a2 = plan;
    else atomic_fetch_add(&violations, 1);
    int bad = atomic_exchange(&bad_response, 0);
    if (bad == 1) object->type = 99;
    if (bad == 2) object->buffer.length = 1;
    if (bad == 3) object->buffer.pointer = NULL;
    pause_transaction();
    return object;
}
static void kfree(void *p) { atomic_fetch_sub(&allocations, 1); free(p); }
#include "driver_functions.h"
struct worker { struct excalibur_wmi_data *drv; struct device *hwmon; int type; };
static void *worker(void *argument)
{
    struct worker *w = argument;
    for (int i = 0; i < 400; i++) {
        long value;
        if (w->type == 0) {
            assert(!excalibur_hwmon_read(w->hwmon, hwmon_fan, hwmon_fan_input, i % 2, &value));
            assert(value == (i % 2 ? 3456 : 2345));
        } else if (w->type == 1) {
            assert(!excalibur_hwmon_write(w->hwmon, hwmon_pwm, hwmon_pwm_input, 0, i % 4 + 1));
            assert(!excalibur_hwmon_read(w->hwmon, hwmon_pwm, hwmon_pwm_input, 0, &value));
            assert(value >= 1 && value <= 4);
        } else {
            mutex_lock(&w->drv->lock);
            assert(!excalibur_set(w->drv, EXCALIBUR_SET_LED, 5, 0x1222d3ee));
            mutex_unlock(&w->drv->lock);
        }
    }
    return NULL;
}
int main(void)
{
    struct excalibur_wmi_data drivers[2] = {0};
    struct wmi_device devices[2] = {0};
    struct device parents[2] = {0}, hwmons[2] = {0}, led = {0};
    for (int i = 0; i < 2; i++) {
        pthread_mutexattr_t attr;
        pthread_mutexattr_init(&attr);
        pthread_mutexattr_settype(&attr, PTHREAD_MUTEX_ERRORCHECK);
        pthread_mutex_init(&drivers[i].lock.mutex, &attr);
        pthread_mutexattr_destroy(&attr);
        drivers[i].wdev = &devices[i]; drivers[i].has_raw_fanspeed = true;
        parents[i].data = &drivers[i]; hwmons[i].parent = &parents[i];
    }
    pthread_t threads[4];
    struct worker workers[] = {{&drivers[0], &hwmons[0], 0}, {&drivers[0], &hwmons[0], 1},
                               {&drivers[0], &hwmons[0], 2}, {&drivers[1], &hwmons[1], 0}};
    for (int i = 0; i < 4; i++) assert(!pthread_create(&threads[i], NULL, worker, &workers[i]));
    for (int i = 0; i < 4; i++) pthread_join(threads[i], NULL);
    assert(!atomic_load(&violations) && !pending && !atomic_load(&allocations));
    puts("PASS: concurrent telemetry/RGB/plans and two device instances serialize WMI request-response transactions");
    long value;
    for (int bad = 1; bad <= 3; bad++) {
        atomic_store(&bad_response, bad);
        assert(excalibur_hwmon_read(&hwmons[0], hwmon_fan, hwmon_fan_input, 0, &value) == -EIO);
        assert(!excalibur_hwmon_read(&hwmons[0], hwmon_fan, hwmon_fan_input, 0, &value));
    }
    atomic_store(&failures, 1);
    assert(excalibur_hwmon_write(&hwmons[0], hwmon_pwm, hwmon_pwm_input, 0, 2) == -EIO);
    assert(!excalibur_hwmon_write(&hwmons[0], hwmon_pwm, hwmon_pwm_input, 0, 2));
    assert(!atomic_load(&allocations));
    puts("PASS: malformed responses and firmware failures release locks and buffers");
    int before = atomic_load(&calls);
    assert(excalibur_hwmon_read(&hwmons[0], hwmon_fan, hwmon_fan_input, -1, &value) == -EINVAL);
    assert(excalibur_hwmon_write(&hwmons[0], hwmon_pwm, hwmon_pwm_input, 0, 5) == -EINVAL);
    assert(excalibur_hwmon_write(&hwmons[0], hwmon_pwm, hwmon_fan_label, 0, 2) == -EOPNOTSUPP);
    assert(before == atomic_load(&calls));
    puts("PASS: unsupported channels, attributes and plans send no WMI command");
    led.parent = &parents[0];
    for (int i = 0; i < 3; i++) {
        drivers[0].zones[i].cdev.dev = &led;
        drivers[0].zones[i].zone_id = 3 + i;
        drivers[0].zones[i].mode = 1; drivers[0].zones[i].r = 10 + i;
    }
    assert(!excalibur_kbd_brightness_set(&drivers[0].zones[0].cdev, LED_FULL));
    for (int i = 0; i < 3; i++) {
        assert(colors[3+i] == (0x12000000u | ((10u+i) << 16)));
        assert(excalibur_kbd_brightness_get(&drivers[0].zones[i].cdev) == 2);
    }
    atomic_store(&fail_after, 2);
    assert(excalibur_kbd_brightness_set(&drivers[0].zones[0].cdev, LED_HALF) == -EIO);
    for (int i = 0; i < 3; i++) assert(drivers[0].zones[i].brightness == 1);
    assert(!excalibur_kbd_brightness_set(&drivers[0].zones[0].cdev, LED_FULL));
    puts("PASS: blocking brightness preserves per-zone colors and reports partial firmware failures");
    for (int i = 0; i < 2; i++) pthread_mutex_destroy(&drivers[i].lock.mutex);
    puts("4 driver transaction checks passed (mock WMI; no hardware access)");
}


// Copyright 2014 Toggl Desktop developers

// No exceptions should be thrown from this class.
// If pointers to models are returned from this
// class, the ownership does not change and you
// must not delete the pointers you got.

#include "idle.h"

#include "util/formatter.h"
#include "gui.h"
#include "model/time_entry.h"

namespace toggl {

Idle::Idle(GUI *ui)
    : last_idle_seconds_reading_(0)
, last_idle_started_(0)
, last_sleep_started_(0)
, stop_timer_triggered_(false)
, ui_(ui) {
}

bool Idle::ShouldStopTimerOnIdle(const Poco::Int64 idle_seconds) {
    if (!settings_.stop_timer_on_idle || stop_timer_triggered_) {
        return false;
    }

    // 需求要求"空闲提醒的时间点触发之后"才生效。
    // last_idle_started_ 正是空闲提醒阈值到达时记下的空闲起点。
    if (!last_idle_started_) {
        return false;
    }

    Poco::Int64 minutes = settings_.stop_timer_on_idle_minutes;
    if (minutes <= 0) {
        return false;
    }

    // 如果用户把停止时间配得比空闲提醒还短，按空闲提醒时间算，
    // 否则"提醒还没触发"会让这个配置永远不生效。
    if (settings_.idle_minutes > minutes) {
        minutes = settings_.idle_minutes;
    }

    if (idle_seconds < minutes * 60) {
        return false;
    }

    stop_timer_triggered_ = true;
    return true;
}

void Idle::SetIdleSeconds(
    const Poco::Int64 idle_seconds,
    User *current_user) {
    /*
    {
        std::stringstream ss;
        ss << "SetIdleSeconds idle_seconds=" << idle_seconds;
        logger.debug(ss.str());
    }
    */
    if (!current_user) {
        return;
    }
    try {
        if (current_user) {
            computeIdleState(idle_seconds, current_user);
        }
    } catch(const Poco::Exception& exc) {
        logger.error(exc.displayText());
    } catch(const std::exception& ex) {
        return logger.error(ex.what());
    } catch(const std::string & ex) {
        return logger.error(ex);
    }
    last_idle_seconds_reading_ = idle_seconds;
}

void Idle::computeIdleState(
    const Poco::Int64 idle_seconds,
    User *current_user) {
    if (settings_.idle_minutes &&
            (idle_seconds >= (settings_.idle_minutes*60)) &&
            !last_idle_started_) {
        last_idle_started_ = time(nullptr) - idle_seconds;

        logger.debug("User is idle since ", last_idle_started_);

        return;
    }

    if (last_idle_started_ &&
            idle_seconds < last_idle_seconds_reading_) {
        time_t now = time(nullptr);

        TimeEntry *te = current_user->RunningTimeEntry();
        if (!te) {
            logger.warning("Time entry is not tracking, ignoring idleness");
        } else if (Formatter::AbsDuration(te->DurationInSeconds())
                   < last_idle_seconds_reading_) {
            logger.warning("Time entry duration is less than idle, ignoring");
        } else if (settings_.use_idle_detection) {
            std::stringstream since;
            since << "You have been idle since "
                  << Formatter::FormatTimeForTimeEntryEditor(
                      last_idle_started_);

            int minutes = static_cast<int>((now - last_idle_started_) / 60);
            std::stringstream duration;
            duration << "(" << minutes << " minute";
            if (minutes != 1) {
                duration << "s";
            }
            duration << ")";

            logger.debug(since.str());
            logger.debug(duration.str());

            view::TimeEntry entry_view;
            current_user->related.ProjectLabelAndColorCode(te, &entry_view);

            poco_check_ptr(ui_);
            ui_->DisplayIdleNotification(te->GUID(),
                                         since.str(),
                                         duration.str(),
                                         last_idle_started_,
                                         te->Description(),
                                         entry_view.ProjectLabel,
                                         entry_view.TaskLabel,
                                         entry_view.Color);
        }

        logger.debug("User is not idle since ", now);

        last_idle_started_ = 0;
        // 用户已回到电脑，允许下一轮空闲周期再次触发自动停止。
        stop_timer_triggered_ = false;
    }
}

}  // namespace toggl
